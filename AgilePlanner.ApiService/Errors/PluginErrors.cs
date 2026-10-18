using AgilePlanner.PluginSdk;
using System.Collections.Generic;

namespace AgilePlanner.ApiService.Errors;

/// <summary>
/// What installing, removing or configuring a plugin is refused for, and why a version cannot be
/// installed at all.
/// </summary>
/// <remarks>
/// Read by system administrators, so several name a deployment setting: the fix is there rather
/// than anywhere in the app.
/// </remarks>
public static class PluginErrors
{
    // ------------------------------------------------- the install endpoints

    public static ApiError PackageIdRequired() => new(
        "plugins.packageIdRequired",
        "A package id is required.");

    public static ApiError NotInCatalog(string package) => new(
        "plugins.notInCatalog",
        $"No configured catalog offers '{package}'.",
        ("package", package));

    public static ApiError VersionNotInCatalog(string package, string version) => new(
        "plugins.versionNotInCatalog",
        $"No configured catalog offers '{package}' {version}.",
        ("package", package),
        ("version", version));

    public static ApiError CatalogAddress() => new(
        "plugins.catalogAddress",
        "Enter the full http:// or https:// address of a catalog.");

    public static ApiError CatalogAlreadyAdded() => new(
        "plugins.catalogAlreadyAdded",
        "That catalog has already been added.");

    public static ApiError CatalogNotAddedHere() => new(
        "plugins.catalogNotAddedHere",
        "That catalog was not added here. Catalogs set by the deployment are changed on the server, " +
        "not from this page.");

    public static ApiError RestartNotSupervised() => new(
        "plugins.restartNotSupervised",
        "This server is not set up to restart itself. Restart the API the way your deployment " +
        "normally does.");

    /// <param name="keys">The refused keys, which a client can highlight; the sentence does not list them.</param>
    public static ApiError UndeclaredSettings(IReadOnlyList<string> keys) => new(
        "plugins.undeclaredSettings",
        "These keys are not declared by the plugin at this scope.",
        ("keys", keys));

    // ----------------------------------- compatibility, read with the catalog

    public static ApiError SdkUnreadable(string name, string version, string sdk) => new(
        "plugins.sdkUnreadable",
        $"{name} {version} can't be installed: its plugin SDK requirement ('{sdk}') could not be read.",
        ("name", name),
        ("version", version),
        ("sdk", sdk));

    public static ApiError SdkNewer(string name, string version, int wanted, int provided) => new(
        "plugins.sdkNewer",
        $"{name} {version} requires plugin SDK {wanted}, and this server provides {provided}. " +
        "Upgrade AgilePlanner to install this version.",
        ("name", name),
        ("version", version),
        ("wanted", wanted),
        ("provided", provided));

    public static ApiError SdkOlder(string name, string version, int wanted, int provided) => new(
        "plugins.sdkOlder",
        $"{name} {version} requires plugin SDK {wanted}, and this server provides {provided}.",
        ("name", name),
        ("version", version),
        ("wanted", wanted),
        ("provided", provided));

    // ---------------------------------------------------------- the installer

    public static ApiError InvalidPackageId(string package) => new(
        "plugins.invalidPackageId",
        $"'{package}' is not a valid package id.",
        ("package", package));

    public static ApiError NoInstallDirectory() => new(
        "plugins.noInstallDirectory",
        "No plugins directory is configured (Plugins:Directory), so there is nowhere to install to.");

    public static ApiError NoFeed() => new(
        "plugins.noFeed",
        "No plugin feed is configured (Plugins:Feed).");

    public static ApiError FeedUnreadable(string feed) => new(
        "plugins.feedUnreadable",
        $"Could not read the plugin feed at {feed}.",
        ("feed", feed));

    public static ApiError NotInFeed(string package) => new(
        "plugins.notInFeed",
        $"'{package}' was not found in the feed.",
        ("package", package));

    public static ApiError DownloadFailed(string package, string version) => new(
        "plugins.downloadFailed",
        $"Could not download {package} {version} from the feed.",
        ("package", package),
        ("version", version));

    public static ApiError IntegrityMismatch(string package, string version) => new(
        "plugins.integrityMismatch",
        $"{package} {version} does not match what the catalog describes and was not installed. " +
        "The feed may be serving a different package.",
        ("package", package),
        ("version", version));

    /// <param name="reason">What went wrong while unpacking, which stays English: it is a diagnostic.</param>
    public static ApiError UnpackFailed(string package, string version, string reason) => new(
        "plugins.unpackFailed",
        $"{package} {version} downloaded but could not be unpacked: {reason}",
        ("package", package),
        ("version", version),
        ("reason", reason));

    public static ApiError NothingToRemove() => new(
        "plugins.nothingToRemove",
        "No plugins directory is configured, so nothing can be removed.");

    public static ApiError NotInstalledHere(string package) => new(
        "plugins.notInstalledHere",
        $"{package} is not installed here. Plugins that came with the server are removed on the server.",
        ("package", package));

    // --------------------------------------------- a plugin's own calls refused

    /// <param name="reason">Why, as the host's authorizer wrote it. It stays English: it is a diagnostic.</param>
    public static ApiError AccessDenied(string plugin, string capability, long projectId, string reason) => new(
        "plugins.accessDenied",
        $"Plugin '{plugin}' was denied '{capability}' on project {projectId}: {reason}",
        ("plugin", plugin),
        ("capability", capability),
        ("projectId", projectId),
        ("reason", reason));

    /// <param name="limit">Which ceiling, as the host names it ("writes per request").</param>
    public static ApiError QuotaExceeded(string plugin, string limit, int value) => new(
        "plugins.quotaExceeded",
        $"Plugin '{plugin}' exceeded the {limit} limit of {value}.",
        ("plugin", plugin),
        ("limit", limit),
        ("value", value));
}
