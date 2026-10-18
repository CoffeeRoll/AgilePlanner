using AgilePlanner.PluginSdk;

namespace AgilePlanner.ApiService.Errors;

/// <summary>
/// What saving the partner-apps menu is refused for.
/// </summary>
public static class PartnerAppErrors
{
    public static ApiError NameTooLong(int max) => new(
        "partnerApps.nameTooLong",
        $"A name may be at most {max} characters.",
        ("count", max));

    public static ApiError BothTargets(string label) => new(
        "partnerApps.bothTargets",
        $"\"{label}\" has both an address and a deployment app. It can follow one or the other.",
        ("label", label));

    public static ApiError NoTarget(string label) => new(
        "partnerApps.noTarget",
        $"\"{label}\" needs either an address or a deployment app to point at.",
        ("label", label));

    public static ApiError ProviderNotConfigured(string provider) => new(
        "partnerApps.providerNotConfigured",
        $"This deployment does not configure a public address for {provider}.",
        ("provider", provider));

    public static ApiError UnsafeAddress() => new(
        "partnerApps.unsafeAddress",
        "An address must start with http:// or https://.");

    public static ApiError TooMany(int max) => new(
        "partnerApps.tooMany",
        $"The menu may hold at most {max} apps.",
        ("count", max));

    /// <summary>
    /// Not a refusal: why a saved entry is missing from the menu, shown to administrators.
    /// </summary>
    public static ApiError NoAddress() => new(
        "partnerApps.noAddress",
        "This entry has no address.");
}
