namespace AgilePlanner.ApiService.Resources;

/// <summary>
/// How many requests a caller may make, from the <c>RateLimiting</c> configuration section.
/// </summary>
/// <remarks>
/// Read once, at startup (<see cref="RateLimiting.AddPlannerRateLimiting"/>). The defaults are the
/// limits every deployment gets; the local development stack raises the per-user one, because its
/// browser tests all run as one administrator (AgilePlanner.AppHost).
/// </remarks>
public sealed class RateLimitOptions
{
    public const string Section = "RateLimiting";

    /// <summary>Requests a minute for one signed-in user, across all their tabs and clients.</summary>
    public int PermitsPerMinute { get; set; } = 600;

    /// <summary>Requests a minute for one address with no user, on the endpoints open to anyone.</summary>
    public int AnonymousPermitsPerMinute { get; set; } = 60;
}
