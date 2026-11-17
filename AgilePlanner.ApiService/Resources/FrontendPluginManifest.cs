namespace AgilePlanner.ApiService.Resources;

/// <summary>
/// plugin.json, as a plugin's frontend build writes it.
/// </summary>
internal sealed class FrontendPluginManifest
{
    public string? Id { get; set; }
    public string? BackendPlugin { get; set; }
    public string? Sdk { get; set; }
    public string? Version { get; set; }
    public string? Entry { get; set; }
    public string? Integrity { get; set; }
}
