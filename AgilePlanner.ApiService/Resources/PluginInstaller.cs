using AgilePlanner.ApiService.Errors;
using AgilePlanner.PluginSdk;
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
    /// <summary>
    /// Where installed plugins go - the same directory the loader probes first.
    /// </summary>
    public string? InstallDirectory => _configuration["Plugins:Directory"];

    /// <summary>
    /// Serialises read-modify-write of the pointer file.
    /// </summary>
    /// <remarks>
    /// Static because the pointer is a process-wide resource and this type is resolved per request.
    /// Installs are administrator-initiated and rare, so a plain lock is the right size of solution.
    ///
    /// This covers ONE process. Two API replicas sharing a plugins volume can still lose an entry to
    /// a concurrent read-modify-write; that needs a lock file, and Specs/PluginActivation.md records
    /// it as an open question rather than pretending this handles it.
    /// </remarks>
    private static readonly object _stateLock = new();

    /// <summary>
    /// The v3 service index of the feed plugins are installed from.
    /// </summary>
    private string? FeedIndex => _configuration["Plugins:Feed"];

    /// <summary>
    /// What an install or a removal did. A refusal carries its coded <see cref="Error"/>; a success
    /// only the English the response reports, since the web client writes its own.
    /// </summary>
    public sealed record InstallResult(bool Installed, string Message, string? Version = null)
    {
        public ApiError? Error { get; init; }

        public static InstallResult Refused(ApiError error) => new(false, error.Detail) { Error = error };
    }

    /// <summary>
    /// What became of a directory passed to <see cref="Discard"/>.
    /// </summary>
    /// <remarks>
    /// The distinction that matters is <see cref="Deleted"/> versus <see cref="MovedAside"/>: both
    /// free the path, so an install treats them alike, but only one actually freed the disk - and an
    /// uninstall has to say so, because "removed" and "removed, and still there until you restart"
    /// are different answers to the person who clicked the button.
    /// </remarks>
    internal enum DiscardOutcome
    {
        /// <summary>
        /// There was nothing there to begin with.
        /// </summary>
        Absent,
        /// <summary>
        /// Gone.
        /// </summary>
        Deleted,
        /// <summary>
        /// Renamed out of the way; <see cref="PurgeRemoved"/> clears it at the next start.
        /// </summary>
        MovedAside,
        /// <summary>
        /// Neither worked. The path is still occupied.
        /// </summary>
        Failed,
    }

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
            return InstallResult.Refused(PluginErrors.InvalidPackageId(packageId));
        }
        if (string.IsNullOrWhiteSpace(InstallDirectory))
        {
            return InstallResult.Refused(PluginErrors.NoInstallDirectory());
        }
        if (string.IsNullOrWhiteSpace(FeedIndex))
        {
            return InstallResult.Refused(PluginErrors.NoFeed());
        }

        var client = _httpFactory.CreateClient("plugin-installer");
        var flatContainer = await ResolveFlatContainerAsync(client, FeedIndex!, ct);
        if (flatContainer is null)
        {
            return InstallResult.Refused(PluginErrors.FeedUnreadable(FeedIndex!));
        }

        var lower = packageId.ToLowerInvariant();
        version ??= await LatestVersionAsync(client, flatContainer, lower, ct);
        if (version is null)
        {
            return InstallResult.Refused(PluginErrors.NotInFeed(packageId));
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
            return InstallResult.Refused(PluginErrors.DownloadFailed(packageId, version));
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
                return InstallResult.Refused(PluginErrors.IntegrityMismatch(packageId, version));
            }
        }

        try
        {
            Activate(packageId, version, payload);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Could not unpack {Package}", packageId);

            // Nothing is cleaned up here, and now nothing NEEDS to be. The unpack wrote into a new
            // directory that the pointer does not name, so a failure leaves the running plugin
            // exactly as it was and leaves behind only an unreferenced directory, which is
            // collected at the next start. There is no rollback because nothing was taken away.
            return InstallResult.Refused(PluginErrors.UnpackFailed(packageId, version, ex.Message));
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
            return InstallResult.Refused(PluginErrors.InvalidPackageId(packageId));
        }
        if (string.IsNullOrWhiteSpace(InstallDirectory))
        {
            return InstallResult.Refused(PluginErrors.NothingToRemove());
        }

        lock (_stateLock)
        {
            var state = PluginState.ReadOrAdopt(InstallDirectory!, out _, _logger);
            if (state.For(packageId)?.Active is null)
            {
                return InstallResult.Refused(PluginErrors.NotInstalledHere(packageId));
            }

            // Removing a LINE, not a directory. Nothing on disk is touched, so there is no delete of
            // a loaded assembly to fail, no rename-aside to get wrong, and no exception type to
            // catch. The directory becomes unreferenced and is collected at the next start.
            //
            // This replaced a Discard() call whose rename-aside path had never once run, because it
            // was guarded on IOException and deleting a directory holding a loaded assembly raises
            // UnauthorizedAccessException. That bug is not fixed here so much as deleted.
            state.Plugins.Remove(packageId);
            PluginState.Write(InstallDirectory!, state);
        }

        _logger.LogInformation("Uninstalled {Package}; its directory is now unreferenced.", packageId);
        return new(true,
            $"{packageId} removed. Its pages are gone now; anything it does on the server " +
            $"stops when the API restarts. Its data and settings are kept.");
    }

    /// <summary>
    /// Deletes plugin directories nothing points at. Called at startup, when nothing is loaded.
    /// </summary>
    /// <remarks>
    /// One rule - <b>unreferenced is garbage</b> - replacing the <c>.removed</c> / <c>.previous</c> /
    /// <c>.installing</c> glob sweep this grew out of. Those suffixes existed to mark directories
    /// that an operation had failed to remove at the time; with activation as a pointer swap, no
    /// operation ever needs to remove anything at the time, so the marks have nothing to record.
    ///
    /// <para>
    /// Runs only when the pointer file was actually READ. A synthesised state is a guess about what
    /// is live, and deleting on a guess would collect a working plugin - so an unreadable or absent
    /// file means "collect nothing", which is the safe direction to be wrong in.
    /// </para>
    /// </remarks>
    public void CollectGarbage()
    {
        if (string.IsNullOrWhiteSpace(InstallDirectory) || !Directory.Exists(InstallDirectory))
        {
            return;
        }

        lock (_stateLock)
        {
            var state = PluginState.ReadOrAdopt(InstallDirectory!, out var existed, _logger);
            if (!existed)
            {
                return;
            }

            var keep = new HashSet<string>(state.ReferencedDirectories(), StringComparer.OrdinalIgnoreCase);
            foreach (var directory in Directory.GetDirectories(InstallDirectory!))
            {
                var name = Path.GetFileName(directory);
                if (keep.Contains(name))
                {
                    continue;
                }
                // Nothing is loaded yet at startup, so this genuinely deletes. A failure is logged
                // and retried next start: a leftover directory is untidy, never incorrect, because
                // the loader only ever looks at what the pointer names.
                if (Discard(directory) is DiscardOutcome.Deleted)
                {
                    _logger.LogInformation("Collected {Directory}; nothing referenced it.", directory);
                }
            }
        }
    }

    /// <summary>
    /// The directory holding the live copy of a plugin, or null when it is not installed.
    /// </summary>
    /// <remarks>
    /// The only supported way to answer "where is this plugin". Callers used to compose
    /// <c>&lt;InstallDirectory&gt;/&lt;packageId&gt;</c>, which stopped being true the moment a
    /// directory carried its version.
    /// </remarks>
    public string? ActiveDirectoryOf(string packageId)
    {
        if (string.IsNullOrWhiteSpace(InstallDirectory))
        {
            return null;
        }
        lock (_stateLock)
        {
            var active = PluginState.ReadOrAdopt(InstallDirectory!, out _, _logger).For(packageId)?.Active;
            return active is null ? null : Path.Combine(InstallDirectory!, active.Dir);
        }
    }

    /// <summary>
    /// Package ids this directory has an active version for.
    /// </summary>
    public IReadOnlyList<string> InstalledPackageIds()
    {
        if (string.IsNullOrWhiteSpace(InstallDirectory))
        {
            return [];
        }
        lock (_stateLock)
        {
            var state = PluginState.ReadOrAdopt(InstallDirectory!, out _, _logger);
            return [.. state.Plugins.Where(p => p.Value.Active is not null).Select(p => p.Key)];
        }
    }

    /// <summary>
    /// Unpacks a package into a NEW directory and makes it the live one (Specs/PluginActivation.md).
    /// </summary>
    /// <remarks>
    /// Purely additive up to the last line. The package is written into a directory nothing points
    /// at, checked, and only then named by the pointer - so every failure before that leaves the
    /// running plugin untouched and leaves behind nothing but garbage.
    ///
    /// <para>
    /// What is NOT here is the point of it. There is no staging directory, no
    /// <c>Directory.Move</c> of the unpacked tree, no <c>.previous</c> rename, and no rollback -
    /// because there is nothing to roll back. The directory move this replaces is the operation that
    /// failed: Windows refuses to move a directory while anything holds a handle inside it, and
    /// after writing tens of assemblies something usually does. Retrying it was a probability, and
    /// the two largest plugins lost the bet.
    /// </para>
    /// </remarks>
    internal void Activate(string packageId, string version, byte[] package)
    {
        var root = InstallDirectory!;
        Directory.CreateDirectory(root);
        var directoryName = FreeDirectoryName(root, packageId, version);
        var destination = Path.Combine(root, directoryName);

        Unpack(package, destination);

        // The completeness check the `.installing` suffix was reaching for, done properly: the two
        // files the loader needs must be there before this version is allowed to become live.
        var entryDll = Path.Combine(destination, packageId + ".dll");
        if (!File.Exists(entryDll))
        {
            throw new InvalidOperationException(
                $"the package contains no {packageId}.dll, so the loader would never find it");
        }

        lock (_stateLock)
        {
            var state = PluginState.ReadOrAdopt(root, out _, _logger);
            var entry = state.For(packageId) ?? new PluginStateEntry();
            // The outgoing version is retained, which is what makes a rollback a pointer swap
            // rather than a re-download. Garbage collection keeps exactly these two.
            entry.Previous = entry.Active;
            entry.Active = new PluginVersionRef(directoryName, version);
            state.Plugins[packageId] = entry;

            // The install happens HERE, in one atomic file replace, and not before.
            PluginState.Write(root, state);
        }

        _logger.LogInformation("Activated {Package} {Version} from {Dir}", packageId, version, directoryName);
    }

    /// <summary>
    /// A directory name for this version that is not already taken.
    /// </summary>
    /// <remarks>
    /// Never reuses an existing directory, even an unreferenced one. A leftover from a crashed
    /// install could otherwise be merged into, producing a mixture of two versions that passes
    /// every check; and an unreferenced directory may still hold LOADED assemblies from the version
    /// just replaced, so deleting it to make room is exactly the move that cannot be relied on.
    /// Installing must always be able to make progress without deleting anything.
    /// </remarks>
    private static string FreeDirectoryName(string root, string packageId, string version)
    {
        var name = $"{packageId}@{version}";
        if (!Directory.Exists(Path.Combine(root, name)))
        {
            return name;
        }
        for (var attempt = 2; ; attempt++)
        {
            var candidate = $"{name}+{attempt}";
            if (!Directory.Exists(Path.Combine(root, candidate)))
            {
                return candidate;
            }
        }
    }

    /// <summary>
    /// Writes the package's <c>plugin/</c> folder into a directory of its own.
    /// </summary>
    internal void Unpack(byte[] package, string destination)
    {
        Directory.CreateDirectory(destination);
        using var archive = new ZipArchive(new MemoryStream(package), ZipArchiveMode.Read);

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
            var target = Path.GetFullPath(Path.Combine(destination, relative));
            // Zip entries are attacker-controlled names; a "../" would otherwise write anywhere
            // the process can reach.
            if (!target.StartsWith(Path.GetFullPath(destination), StringComparison.Ordinal))
            {
                throw new InvalidOperationException($"the package tries to write outside its directory ({entry.FullName})");
            }
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            entry.ExtractToFile(target, overwrite: true);
        }
    }


    private async Task<string?> ResolveFlatContainerAsync(HttpClient client, string index, CancellationToken ct)
        => await ResolveResourceAsync(client, index, "PackageBaseAddress", ct);

    /// <summary>
    /// The feed's own service index tells us where things are; nothing is hard-coded.
    /// </summary>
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
    /// Gets rid of a directory that may hold assemblies this process has loaded. Never throws.
    /// </summary>
    /// <remarks>
    /// Windows locks the file backing a loaded assembly; Linux lets it be unlinked while open,
    /// which is why the container is unaffected and a developer's machine is not - the same split
    /// <see cref="Uninstall"/> already handles. A rename still works when a delete does not, and a
    /// directory whose name no longer matches its entry assembly is ignored by the loader, so
    /// moving it aside is safe until <see cref="PurgeRemoved"/> clears it at the next start.
    ///
    /// The timestamp keeps repeated attempts from colliding: without it, a second update in one
    /// session would find its own leftover in the way and have nowhere to put this one.
    /// </remarks>
    internal DiscardOutcome Discard(string directory)
    {
        if (!Directory.Exists(directory))
        {
            return DiscardOutcome.Absent;
        }
        try
        {
            Directory.Delete(directory, recursive: true);
            return DiscardOutcome.Deleted;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Both types, because the interesting one is UnauthorizedAccessException: that is what
            // a loaded assembly raises, and it does not derive from IOException.
            _logger.LogDebug(ex, "Could not delete {Directory}; moving it aside instead.", directory);
        }

        try
        {
            Directory.Move(directory, $"{directory}.{DateTime.UtcNow:yyyyMMddHHmmssfff}.removed");
            return DiscardOutcome.MovedAside;
        }
        catch (Exception ex)
        {
            // Nothing left to try, and nothing worth failing an install over: a leftover directory
            // is untidy, while refusing an update that has already been written is a broken button.
            // Uninstall does report it, because there the directory IS the operation.
            _logger.LogWarning(ex,
                "Could not remove or rename {Directory}. It is stale and can be deleted by hand.",
                directory);
            return DiscardOutcome.Failed;
        }
    }

    // MoveWithRetry used to live here: it moved the freshly unpacked staging directory into place,
    // retrying five times over about a second because "Windows refuses to move a directory while
    // anything holds a handle inside it, and something usually does for a moment after tens of
    // assemblies are written - a virus scanner or the indexer reading what just appeared."
    //
    // That comment was correct, and the retry budget was a probability rather than a fix. It lost
    // the race for the two plugins that ship their own EF Core and Npgsql - nine files instead of
    // three - while every smaller plugin updated fine, which is why tests using the smallest
    // package never caught it.
    //
    // It is gone rather than lengthened: nothing moves a directory any more. See Activate.
}
