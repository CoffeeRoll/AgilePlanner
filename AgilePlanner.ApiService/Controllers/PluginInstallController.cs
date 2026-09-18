using AgilePlanner.ApiService.Resources;
using AgilePlanner.DataAccess.PlannerContext.Data;
using AgilePlanner.DataAccess.PlannerContext.Entities.Account;
using Microsoft.EntityFrameworkCore;
using AgilePlanner.ApiService.Services;
using AgilePlanner.Dtos.Plugins;
using AutoMapper;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Controllers;

/// <summary>
/// Browsing and installing plugins from the configured catalogs
/// (Specs/PluginInstallation.md).
///
/// <para>
/// <b>System administrators only, and not merely for tidiness.</b> Installing a plugin puts an
/// assembly on disk that the API loads into its own process at the next restart, with the host's
/// permissions. That is the most consequential thing this API can be asked to do.
/// </para>
///
/// <para>
/// The catalogs are the trust boundary: an administrator trusts a catalog, and the plugins in it
/// inherit that. So nothing outside a configured catalog can be installed, however well-formed
/// the request - and the catalog URLs are deployment configuration a caller cannot supply.
/// </para>
/// </summary>
[ApiController]
[Authorize]
[Route("api/v1/system/plugins")]
public class PluginInstallController(
    PluginInstaller _installer,
    PluginCatalogReader _catalog,
    ApplicationDbContext _db,
    IConfiguration _configuration,
    IMapper _mapper) : PlannerControllerBase
{
    /// <summary>
    /// What the catalogs offer, merged with what is already installed.
    ///
    /// One call rather than two, because every interesting state is a RELATION between them:
    /// update-available, installed-but-not-loaded, installed-from-a-catalog-that-is-now-gone.
    /// </summary>
    [HttpGet("available")]
    public async Task<IActionResult> Available(CancellationToken ct)
    {
        if (!SystemAdmin.IsSystemAdmin(User))
        {
            return Forbid();
        }

        var catalog = await _catalog.ReadAsync(ct);

        var loadedIds = LoadedPackageIds(PluginCatalog.Plugins);

        // Installed but not live - awaiting the restart, or failed to load. Computed rather than
        // remembered, so it clears itself and so a plugin that never loads stays visible.
        var pending = PendingRestart(
            _installer.InstalledPackageIds().Select(id => new PluginLiveness(
                PackageId: id,
                Loaded: loadedIds.Contains(id),
                OnDiskVersion: DiskVersion(id),
                LoadedVersion: InstalledVersion(id))));

        var plugins = catalog.Plugins.Select(p =>
        {
            var installedVersion = InstalledVersion(p.Id);
            // What is on disk can be NEWER than what is loaded: an update writes the new version
            // beside the running one and takes effect on restart.
            var onDisk = DiskVersion(p.Id) ?? installedVersion;
            var awaitingRestart = pending.Contains(p.Id);
            var latest = p.LatestCompatible;
            return new AvailablePluginDto
            {
                Id = p.Id,
                Name = p.Name,
                Summary = p.Summary,
                Source = p.Source,
                CatalogName = p.CatalogName,
                Publisher = p.Publisher,
                Installed = loadedIds.Contains(p.Id) || onDisk is not null,
                // The version that will be running after a restart, which is what the user just
                // chose. Reporting the loaded one made a completed update look like it had not
                // happened.
                InstalledVersion = onDisk ?? installedVersion,
                // An update already applied is not an update still available.
                UpdateAvailable = !awaitingRestart && onDisk is not null && latest is not null
                                  && !string.Equals(onDisk, latest.Version, StringComparison.Ordinal),
                LatestCompatibleVersion = latest?.Version,
                Versions = _mapper.Map<List<PluginVersionDto>>(p.Versions),
            };
        }).ToList();

        return Ok(new AvailablePluginsDto
        {
            Sources = _mapper.Map<List<PluginCatalogSourceDto>>(catalog.Sources),
            Plugins = plugins,
            PendingRestart = pending,
            // Whether the Restart now button is offered at all. Presenting it where nothing would
            // bring the API back would turn one click into an outage.
            CanRestart = _configuration.GetValue("Plugins:RestartSupervised", false),
        });
    }

    /// <summary>
    /// Installs a plugin, or upgrades one already present.
    ///
    /// 200 with what happened rather than 201: the interesting part is not that something was
    /// created but that the frontend works now and the backend works after a restart, and the
    /// caller has to be told the second half.
    /// </summary>
    [HttpPost("install")]
    public async Task<IActionResult> Install([FromBody] InstallPluginRequest request, CancellationToken ct)
    {
        if (!SystemAdmin.IsSystemAdmin(User))
        {
            return Forbid();
        }
        if (string.IsNullOrWhiteSpace(request.PackageId))
        {
            return BadRequest(new { message = "A package id is required." });
        }

        // Resolved through the catalog, never straight from the feed. The catalog is what carries
        // the integrity hash and what an administrator was shown before agreeing - installing
        // something it does not describe would install something nobody approved.
        var found = await _catalog.FindAsync(request.PackageId, request.Version, ct);
        if (found is null)
        {
            return BadRequest(new
            {
                installed = false,
                message = request.Version is null
                    ? $"No configured catalog offers '{request.PackageId}'."
                    : $"No configured catalog offers '{request.PackageId}' {request.Version}.",
            });
        }

        var (plugin, version) = found.Value;
        if (!version.Compatible)
        {
            // Shown in the list but refused here, which is the same rule stated twice on purpose:
            // the list explains why it is greyed out, and this stops a hand-made request bypassing
            // the explanation.
            return BadRequest(new
            {
                installed = false,
                message = $"{plugin.Name} {version.Version} {version.IncompatibleReason}",
            });
        }

        var result = await _installer.InstallAsync(
            plugin.Id, version.Version, version.Integrity, ct);

        return result.Installed
            ? Ok(new
            {
                installed = true,
                version = result.Version,
                message = result.Message,
                restartRequired = true,
            })
            : BadRequest(new { installed = false, message = result.Message });
    }



    /// <summary>
    /// The version recorded in an installed plugin's own web manifest, when it has one.
    /// The backend half carries no version of its own that survives publishing.
    /// </summary>
    /// <summary>
    /// The version of the plugin currently LOADED, or null when nothing is loaded for
    /// this package.
    /// </summary>
    private string? InstalledVersion(string packageId) =>
        // Matched on the ASSEMBLY name, not the folder name. A plugin directory now carries its
        // version (Specs/PluginActivation.md), so the folder is no longer called after the package;
        // the assembly inside it always is.
        VersionIn(PluginCatalog.Plugins
            .FirstOrDefault(p => string.Equals(p.AssemblyName, packageId, StringComparison.OrdinalIgnoreCase))
            ?.Directory, packageId);

    /// <summary>
    /// The version sitting in the install directory, which after an update is NEWER than
    /// the loaded one until the API restarts.
    /// </summary>
    private string? DiskVersion(string packageId) =>
        // Asks the installer where the plugin is rather than composing the path, because which
        // directory is live is now a fact recorded in the pointer file, not a naming convention.
        VersionIn(_installer.ActiveDirectoryOf(packageId), packageId);

    /// <summary>
    /// A plugin folder's version, without loading anything into the process.
    /// </summary>
    /// <remarks>
    /// From the ASSEMBLY, which carries PluginVersion - the version the package was published at
    /// and the one a catalog offers.
    ///
    /// Not from web/plugin.json, which was the obvious-looking source and is the wrong one: that
    /// file carries the frontend npm package's version, which nobody bumps, so every plugin
    /// reported 0.1.0 and an update to 2.0.0 looked like a rollback. It is also absent entirely
    /// from plugins that ship no frontend.
    /// </remarks>
    private static string? VersionIn(string? directory, string packageId)
    {
        if (string.IsNullOrWhiteSpace(directory))
        {
            return null;
        }

        var dll = Path.Combine(directory, packageId + ".dll");
        if (!System.IO.File.Exists(dll))
        {
            return null;
        }
        try
        {
            // Reads metadata only; it does not load the assembly into the process.
            return System.Reflection.AssemblyName.GetAssemblyName(dll).Version?.ToString(3);
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// The package ids of the plugins currently loaded into this process.
    /// </summary>
    /// <remarks>
    /// From the ASSEMBLY name, never from the directory name. A plugin directory is now
    /// <c>&lt;id&gt;@&lt;version&gt;</c> (Specs/PluginActivation.md), so the folder is no longer
    /// called after the package and the assembly inside it always is. Reading the folder here
    /// yielded ids like <c>AgilePlanner.Plugins.Jenkins@1.2.0</c>, which match no package id at
    /// all - so every installed plugin compared as not-loaded and the Plugins page said a restart
    /// was needed forever.
    ///
    /// <para>
    /// A named function rather than a LINQ chain inside <see cref="Available"/> so the choice of
    /// source is testable without a controller, a database, and the static plugin catalog. It went
    /// wrong silently precisely because both strings are on <see cref="LoadedPlugin"/> and the
    /// wrong one still looks like an identifier.
    /// </para>
    /// </remarks>
    internal static HashSet<string> LoadedPackageIds(IEnumerable<LoadedPlugin> loaded) =>
        loaded.Select(p => p.AssemblyName)
              .Where(n => !string.IsNullOrEmpty(n))
              .ToHashSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// One installed plugin, as the pending-restart question needs to see it: is it loaded, and is
    /// what is loaded the same version as what is on disk.
    /// </summary>
    /// <remarks>
    /// Every field is keyed by PACKAGE ID. Stated in the type because the defect this replaced was
    /// precisely a vocabulary mismatch - directory names compared against package ids, which never
    /// matched and left the restart banner permanently on.
    /// </remarks>
    internal sealed record PluginLiveness(
        string PackageId,
        bool Loaded,
        string? OnDiskVersion,
        string? LoadedVersion);

    /// <summary>
    /// Installed plugins that are not yet the running ones - awaiting a restart, or broken. The
    /// condition is computable, so the banner it drives clears itself and a plugin that never loads
    /// stays visibly stuck rather than quietly absent.
    /// </summary>
    /// <remarks>
    /// Takes what it needs rather than reaching for it, so the rule can be tested without a
    /// controller, a database and the static plugin catalog. The caller asks the POINTER which
    /// plugins are installed rather than listing directories - that listing now contains retained
    /// previous versions and not-yet-collected garbage, none of which is pending anything.
    /// </remarks>
    internal static List<string> PendingRestart(IEnumerable<PluginLiveness> installed) =>
        [.. installed
            .Where(p => !p.Loaded
                        // Or something IS loaded, at a different version: an update writes beside
                        // the running copy, so the plugin is still loaded and only the version
                        // gives it away.
                        || !string.Equals(p.OnDiskVersion, p.LoadedVersion, StringComparison.Ordinal))
            .Select(p => p.PackageId)];

    /// <summary>
    /// Adds a catalog. A system-admin action because it decides which publishers this server will
    /// offer code from - though not a new power: installing a plugin is already arbitrary code
    /// execution here, and each install is confirmed with its permissions and licence.
    /// </summary>
    [HttpPost("catalogs")]
    public async Task<IActionResult> AddCatalog([FromBody] AddCatalogRequest request, CancellationToken ct)
    {
        if (!SystemAdmin.IsSystemAdmin(User))
        {
            return Forbid();
        }

        var url = request.Url?.Trim() ?? "";
        // http and https only. Without this, a file:// or similar would make the server read its
        // own disk on request, which is a different feature nobody asked for.
        if (!Uri.TryCreate(url, UriKind.Absolute, out var parsed) ||
            (parsed.Scheme != Uri.UriSchemeHttp && parsed.Scheme != Uri.UriSchemeHttps))
        {
            return BadRequest(new { message = "Enter the full http:// or https:// address of a catalog." });
        }

        if (await _db.PluginCatalogSources.AnyAsync(c => c.Url == url, ct))
        {
            return BadRequest(new { message = "That catalog has already been added." });
        }

        _db.PluginCatalogSources.Add(new PluginCatalogSource
        {
            Url = url,
            AddedAt = DateTime.UtcNow,
            AddedByName = CurrentUser,
        });
        await _db.SaveChangesAsync(ct);

        // Returns the merged view, so the caller sees immediately whether the new catalog could
        // actually be read - which is the question they have.
        return await Available(ct);
    }

    /// <summary>
    /// Removes an added catalog. Deployment-configured ones are not removable here: they are the
    /// operator's baseline, and an app that could delete its own configuration would make that
    /// baseline meaningless.
    /// </summary>
    [HttpDelete("catalogs")]
    public async Task<IActionResult> RemoveCatalog([FromQuery] string url, CancellationToken ct)
    {
        if (!SystemAdmin.IsSystemAdmin(User))
        {
            return Forbid();
        }

        var row = await _db.PluginCatalogSources.FirstOrDefaultAsync(c => c.Url == url, ct);
        if (row is null)
        {
            return BadRequest(new
            {
                message = "That catalog was not added here. Catalogs set by the deployment are " +
                          "changed on the server, not from this page.",
            });
        }

        _db.PluginCatalogSources.Remove(row);
        await _db.SaveChangesAsync(ct);
        return await Available(ct);
    }

    /// <summary>
    /// Removes an installed plugin. Its data, settings and capability grants are kept.
    /// </summary>
    [HttpDelete("{packageId}")]
    public IActionResult Uninstall(string packageId)
    {
        if (!SystemAdmin.IsSystemAdmin(User))
        {
            return Forbid();
        }

        var result = _installer.Uninstall(packageId);
        return result.Installed
            ? Ok(new { removed = true, message = result.Message, restartRequired = true })
            : BadRequest(new { removed = false, message = result.Message });
    }

    /// <summary>
    /// Stops the API so its supervisor starts it again, which is how a plugin's server half comes
    /// into effect.
    ///
    /// <para>
    /// The app cannot restart itself; it can only exit and rely on something else to bring it
    /// back. That is true in the shipped compose file and under Kubernetes, and false for a bare
    /// `dotnet run` - where this would simply stop the API with nothing to recover it. So it is
    /// refused unless the deployment states that restarts are supervised, and the button is not
    /// offered otherwise.
    /// </para>
    /// </summary>
    [HttpPost("restart")]
    public IActionResult Restart([FromServices] IHostApplicationLifetime lifetime,
                                 [FromServices] IConfiguration configuration,
                                 [FromServices] ILogger<PluginInstallController> logger)
    {
        if (!SystemAdmin.IsSystemAdmin(User))
        {
            return Forbid();
        }
        if (!configuration.GetValue("Plugins:RestartSupervised", false))
        {
            return BadRequest(new
            {
                message = "This server is not set up to restart itself. Restart the API the way " +
                          "your deployment normally does.",
            });
        }

        logger.LogWarning("Restart requested by {User} to apply plugin changes.", CurrentUser);

        // Answer first. StopApplication begins a graceful shutdown, and a response written after
        // it has started is a response nobody receives - the caller would see a network error for
        // an operation that in fact worked.
        _ = Task.Run(async () =>
        {
            await Task.Delay(TimeSpan.FromMilliseconds(500));
            lifetime.StopApplication();
        });

        return Ok(new { restarting = true, message = "Restarting. This page will reconnect in a few seconds." });
    }

    public sealed class AddCatalogRequest
    {
        public string? Url { get; set; }
    }

    public sealed class InstallPluginRequest
    {
        public string PackageId { get; set; } = string.Empty;

        /// <summary>
        /// Omit for the newest compatible version the catalogs offer.
        /// </summary>
        public string? Version { get; set; }
    }
}
