using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Resources;

/// <summary>
/// Installs a plugin from a NuGet feed into the plugins directory
/// (Specs/FrontendPlugins.md phase 5).
///
/// <para>
/// A plugin package is not a library - nothing compiles against it. It carries the plugin's
/// publish output and its web bundle under <c>plugin/</c>, so installing one is downloading it and
/// unpacking that single folder. Using NuGet rather than inventing an archive format means
/// versioning, discovery and hosting already exist.
/// </para>
///
/// <para>
/// The backend half needs a restart to take effect: assemblies load once at startup into their own
/// context, and unloading one safely mid-flight is a different problem. The frontend half does
/// not - the manifest endpoint reads the directory per request, so a page refresh picks it up.
/// </para>
/// </summary>
public sealed class PluginInstaller(
    IHttpClientFactory _httpFactory,
    IConfiguration _configuration,
    ILogger<PluginInstaller> _logger)
{
    /// <summary>Where installed plugins go - the same directory the loader probes first.</summary>
    public string? InstallDirectory => _configuration["Plugins:Directory"];

    /// <summary>The v3 service index of the feed plugins are installed from.</summary>
    private string? FeedIndex => _configuration["Plugins:Feed"];

    public sealed record InstallResult(bool Installed, string Message, string? Version = null);

    /// <summary>
    /// Downloads a plugin package and unpacks it. The directory is named after the package id,
    /// because that is what the loader keys on - <c>&lt;name&gt;/&lt;name&gt;.dll</c>.
    /// </summary>
    /// <param name="expectedIntegrity">
    /// The sha384 the catalog says this package has. Verified before anything is unpacked -
    /// a hash that is carried and not checked looks like a guarantee and is not one.
    /// </param>
    public async Task<InstallResult> InstallAsync(
        string packageId, string? version, string? expectedIntegrity, CancellationToken ct)
    {
        // The CALLER'S INPUT is validated before the configuration, deliberately. The id becomes a
        // directory name and a URL segment, so a separator in it is a path traversal carried out
        // with the API's own permissions - and that should be named as such whatever the server
        // happens to be configured with. Checking configuration first answered a caller probing
        // for traversal with "no feed is configured", which is both a worse answer and a worse
        // test: it made the rejection depend on the environment.
        //
        // A rejection rather than a sanitisation: no legitimate package id contains a separator.
        if (packageId.Any(c => c is '/' or '\\' or ':') || packageId.Contains(".."))
        {
            return new(false, $"'{packageId}' is not a valid package id.");
        }
        if (string.IsNullOrWhiteSpace(InstallDirectory))
        {
            return new(false, "No plugins directory is configured (Plugins:Directory), so there is nowhere to install to.");
        }
        if (string.IsNullOrWhiteSpace(FeedIndex))
        {
            return new(false, "No plugin feed is configured (Plugins:Feed).");
        }

        var client = _httpFactory.CreateClient("plugin-installer");
        var flatContainer = await ResolveFlatContainerAsync(client, FeedIndex!, ct);
        if (flatContainer is null)
        {
            return new(false, $"Could not read the plugin feed at {FeedIndex}.");
        }

        var lower = packageId.ToLowerInvariant();
        version ??= await LatestVersionAsync(client, flatContainer, lower, ct);
        if (version is null)
        {
            return new(false, $"'{packageId}' was not found in the feed.");
        }

        var url = $"{flatContainer}{lower}/{version}/{lower}.{version}.nupkg";
        _logger.LogInformation("Installing plugin {Package} {Version} from {Url}", packageId, version, url);

        byte[] payload;
        try
        {
            payload = await client.GetByteArrayAsync(url, ct);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Could not download {Url}", url);
            return new(false, $"Could not download {packageId} {version} from the feed.");
        }

        if (!string.IsNullOrWhiteSpace(expectedIntegrity))
        {
            var actual = "sha384-" + Convert.ToBase64String(SHA384.HashData(payload));
            if (!CryptographicOperations.FixedTimeEquals(
                    Encoding.UTF8.GetBytes(actual), Encoding.UTF8.GetBytes(expectedIntegrity)))
            {
                // The bytes are not the ones the catalog describes. That is either a corrupted
                // download or a feed serving something else, and both mean this must not be
                // unpacked - the whole point of showing an administrator a plugin's permissions
                // is that the thing installed is the thing they were shown.
                _logger.LogError(
                    "Integrity mismatch for {Package} {Version}: catalog says {Expected}, download is {Actual}",
                    packageId, version, expectedIntegrity, actual);
                return new(false,
                    $"{packageId} {version} does not match what the catalog describes and was not " +
                    $"installed. The feed may be serving a different package.");
            }
        }

        try
        {
            Unpack(payload, Path.Combine(InstallDirectory!, packageId));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Could not unpack {Package}", packageId);

            // Remove whatever landed. A half-unpacked folder is worse than no folder: the loader
            // probes the install directory FIRST, so a directory holding one stray assembly
            // shadows the complete copy that shipped in the image, and the plugin disappears
            // instead of merely failing to update.
            try
            {
                var partial = Path.Combine(InstallDirectory!, packageId);
                if (Directory.Exists(partial))
                {
                    Directory.Delete(partial, recursive: true);
                }
            }
            catch (Exception cleanupFailed)
            {
                _logger.LogError(cleanupFailed,
                    "Could not remove the partial install of {Package}; it may shadow the shipped copy.",
                    packageId);
            }

            return new(false, $"{packageId} {version} downloaded but could not be unpacked: {ex.Message}");
        }

        return new(true,
            $"{packageId} {version} installed. Its pages appear after a refresh; the server half " +
            $"starts working after the API restarts.", version);
    }

    /// <summary>
    /// Removes an installed plugin's directory.
    ///
    /// <para>
    /// Its DATA is deliberately untouched. A data-owning plugin's schema stays exactly where it
    /// is, and so do its settings and capability grants, which are keyed on the plugin name.
    /// Uninstalling is frequently a step in troubleshooting or upgrading, and a product that drops
    /// a schema because someone removed a plugin for ten minutes has destroyed something it cannot
    /// give back.
    /// </para>
    ///
    /// <para>
    /// The assembly stays loaded until the API restarts - there is no safe way to unload one
    /// mid-flight - so the plugin keeps working until then. The caller is told, and the pending
    /// list computes the same fact independently.
    /// </para>
    /// </summary>
    public InstallResult Uninstall(string packageId)
    {
        // Same rejection as install, and for the same reason: the id becomes a directory name, so
        // a separator in it deletes something other than a plugin.
        if (packageId.Any(c => c is '/' or '\\' or ':') || packageId.Contains(".."))
        {
            return new(false, $"'{packageId}' is not a valid package id.");
        }
        if (string.IsNullOrWhiteSpace(InstallDirectory))
        {
            return new(false, "No plugins directory is configured, so nothing can be removed.");
        }

        var directory = Path.Combine(InstallDirectory!, packageId);
        if (!Directory.Exists(directory))
        {
            return new(false, $"{packageId} is not installed here. Plugins that came with the server are removed on the server.");
        }

        try
        {
            Directory.Delete(directory, recursive: true);
        }
        catch (IOException ex)
        {
            // Windows locks the file backing a loaded assembly; Linux lets it be unlinked while
            // open, which is why the container is unaffected and a developer's machine is not.
            // Renaming out of the way is the next best thing: the loader ignores it (the entry
            // assembly no longer matches the folder name), and the next start can clear it.
            try
            {
                Directory.Move(directory, directory + ".removed");
                _logger.LogWarning(ex,
                    "Could not delete {Directory} because it is in use; renamed it instead.", directory);
                return new(true,
                    $"{packageId} has been removed and stops working when the API restarts. Its " +
                    $"files are still on disk because they are in use, and are cleared on restart.");
            }
            catch (Exception moveFailed)
            {
                _logger.LogError(moveFailed, "Could not remove {Directory}", directory);
                return new(false,
                    $"{packageId} could not be removed: its files are in use and could not be " +
                    $"moved aside. Restart the API and try again.");
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Could not remove {Directory}", directory);
            return new(false, $"{packageId} could not be removed: {ex.Message}");
        }

        return new(true,
            $"{packageId} removed. Its pages are gone now; anything it does on the server stops " +
            $"when the API restarts. Its data and settings are kept.");
    }

    /// <summary>
    /// Clears directories a previous uninstall could only rename, because the assembly was still
    /// loaded. Called at startup, when nothing holds them.
    /// </summary>
    public void PurgeRemoved()
    {
        if (string.IsNullOrWhiteSpace(InstallDirectory) || !Directory.Exists(InstallDirectory))
        {
            return;
        }
        foreach (var stale in Directory.GetDirectories(InstallDirectory, "*.removed"))
        {
            try
            {
                Directory.Delete(stale, recursive: true);
                _logger.LogInformation("Cleared {Directory}, left by an earlier uninstall.", stale);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Could not clear {Directory}", stale);
            }
        }
    }

    /// <summary>
    /// Writes the package's <c>plugin/</c> folder out as the install directory.
    ///
    /// Unpacked to a temporary directory first and swapped in, so a download that turns out to be
    /// corrupt cannot leave a half-written plugin behind for the loader to trip over on the next
    /// restart.
    /// </summary>
    private static void Unpack(byte[] package, string destination)
    {
        var staging = destination + ".installing";
        Directory.CreateDirectory(staging);
        try
        {
            using (var archive = new ZipArchive(new MemoryStream(package), ZipArchiveMode.Read))
            {
                var entries = archive.Entries
                    .Where(e => e.FullName.StartsWith("plugin/", StringComparison.OrdinalIgnoreCase)
                                && !e.FullName.EndsWith('/'))
                    .ToList();
                if (entries.Count == 0)
                {
                    throw new InvalidOperationException(
                        "the package has no plugin/ folder, so it is not an AgilePlanner plugin package");
                }

                foreach (var entry in entries)
                {
                    var relative = entry.FullName["plugin/".Length..];
                    var target = Path.GetFullPath(Path.Combine(staging, relative));
                    // Zip entries are attacker-controlled names; a "../" would otherwise write
                    // anywhere the process can reach.
                    if (!target.StartsWith(Path.GetFullPath(staging), StringComparison.Ordinal))
                    {
                        throw new InvalidOperationException($"the package tries to write outside its directory ({entry.FullName})");
                    }
                    Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                    entry.ExtractToFile(target, overwrite: true);
                }
            }

            // Replace rather than merge: leftovers from a previous version - an old hashed bundle,
            // a dependency since dropped - would otherwise accumulate forever. The previous copy
            // is moved ASIDE rather than deleted, so a move that fails leaves the plugin as it
            // was instead of removing it and then failing to replace it.
            var previous = destination + ".previous";
            if (Directory.Exists(previous))
            {
                Directory.Delete(previous, recursive: true);
            }
            if (Directory.Exists(destination))
            {
                Directory.Move(destination, previous);
            }

            try
            {
                MoveWithRetry(staging, destination);
            }
            catch
            {
                // Put the old version back. Failing to update is acceptable; losing the installed
                // plugin because an update failed is not.
                if (Directory.Exists(previous) && !Directory.Exists(destination))
                {
                    Directory.Move(previous, destination);
                }
                throw;
            }

            if (Directory.Exists(previous))
            {
                Directory.Delete(previous, recursive: true);
            }
        }
        finally
        {
            if (Directory.Exists(staging))
            {
                Directory.Delete(staging, recursive: true);
            }
        }
    }


    private async Task<string?> ResolveFlatContainerAsync(HttpClient client, string index, CancellationToken ct)
        => await ResolveResourceAsync(client, index, "PackageBaseAddress", ct);

    /// <summary>The feed's own service index tells us where things are; nothing is hard-coded.</summary>
    private async Task<string?> ResolveResourceAsync(
        HttpClient client, string index, string type, CancellationToken ct)
    {
        try
        {
            using var document = JsonDocument.Parse(await client.GetStringAsync(index, ct));
            foreach (var resource in document.RootElement.GetProperty("resources").EnumerateArray())
            {
                if (resource.GetProperty("@type").GetString()?.StartsWith(type, StringComparison.Ordinal) == true)
                {
                    return resource.GetProperty("@id").GetString();
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Could not read the plugin feed index at {Index}", index);
        }
        return null;
    }

    private async Task<string?> LatestVersionAsync(
        HttpClient client, string flatContainer, string lowerId, CancellationToken ct)
    {
        try
        {
            using var document = JsonDocument.Parse(
                await client.GetStringAsync($"{flatContainer}{lowerId}/index.json", ct));
            return document.RootElement.GetProperty("versions").EnumerateArray().LastOrDefault().GetString();
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// Moves a freshly written directory, retrying briefly.
    /// </summary>
    /// <remarks>
    /// Windows refuses to move a directory while anything holds a handle inside it, and something
    /// usually does for a moment after tens of assemblies are written - a virus scanner or the
    /// indexer reading what just appeared. That shows up as "Access to the path ... is denied" on
    /// the STAGING directory, which reads like a permissions problem and is really a timing one.
    /// It hit the plugin with the most files first, which is the tell.
    /// </remarks>
    private static void MoveWithRetry(string source, string destination)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                Directory.Move(source, destination);
                return;
            }
            catch (IOException) when (attempt < 5)
            {
                Thread.Sleep(attempt * 100);
            }
            catch (UnauthorizedAccessException) when (attempt < 5)
            {
                Thread.Sleep(attempt * 100);
            }
        }
    }

}
