namespace AgilePlanner.PluginSdk;

/// <summary>
/// Common configuration shape for providers backed by an external service. Plugins typically
/// subclass this and bind their own section (e.g. "ResourceProviders:MyTool") in
/// <see cref="IAgilePlannerPlugin.ConfigureServices"/>.
/// </summary>
public class ProviderEndpointOptions
{
    /// <summary>
    /// API-reachable base URL of the service (used for metadata enrichment).
    /// </summary>
    public string? BaseUrl { get; set; }

    /// <summary>
    /// Browser-facing base URL, when it differs from <see cref="BaseUrl"/> -
    /// pasted links are matched against both.
    /// </summary>
    public string? PublicUrl { get; set; }

    /// <summary>
    /// Optional API token for enrichment calls that need authentication.
    /// </summary>
    public string? Token { get; set; }

    /// <summary>
    /// Service-account credentials, as an alternative to <see cref="Token"/> for
    /// services where the provider can log in itself with these credentials.
    /// </summary>
    public string? Username { get; set; }

    public string? Password { get; set; }
}
