using AgilePlanner.ApiService.Errors;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using System;
using System.Globalization;
using System.Security.Claims;
using System.Threading;
using System.Threading.RateLimiting;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Resources;

/// <summary>
/// Request rate and body size limits.
/// </summary>
/// <remarks>
/// Neither existed (Specs/CodeQualityReview.md A4). That is defensible for a tool behind a company
/// login and indefensible for something strangers install, which is what this is becoming.
/// <para>
/// The limits here are deliberately generous. The goal is a ceiling on accidents and trivial abuse
/// - a runaway script, a stuck retry loop, someone pasting a 400MB export - not traffic shaping. A
/// limit a real user can reach while working normally is worse than no limit, because it teaches
/// people the app is broken and it is the kind of thing that gets switched off wholesale rather
/// than tuned.
/// </para>
/// </remarks>
public static class RateLimiting
{
    /// <summary>The stricter policy for endpoints that do bulk work.</summary>
    public const string ImportPolicy = "import";

    /// <summary>
    /// Bytes accepted on an import. 8MB against a 1,000-item cap is far more than the cap needs,
    /// which is the point: the request is rejected on SIZE before anything parses it, and the
    /// item count check then gives a message that explains itself.
    /// </summary>
    public const long ImportBodyLimitBytes = 8 * 1024 * 1024;

    /// <summary>Imports a minute for one caller, whatever the configuration says.</summary>
    public const int ImportPermitsPerMinute = 10;

    public static IServiceCollection AddPlannerRateLimiting(this IServiceCollection services, IConfiguration configuration)
    {
        var limits = Limits(configuration);
        return services.AddRateLimiter(options =>
        {
            // 429 rather than the default 503: this is "slow down", not "the server is broken",
            // and a client that cannot tell them apart will retry the wrong one.
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

            options.OnRejected = async (context, token) =>
            {
                // Say when to come back, when that is knowable. Without it a client's only
                // strategy is to guess, and the usual guess is "immediately".
                if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
                {
                    context.HttpContext.Response.Headers.RetryAfter =
                        RetryAfterSeconds(retryAfter).ToString(NumberFormatInfo.InvariantInfo);
                }

                await WriteRefusalAsync(context.HttpContext, token);
            };

            options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context => PartitionFor(context, limits));

            // Bulk import: expensive server-side, and nobody imports repeatedly by hand.
            options.AddPolicy(ImportPolicy, context => RateLimitPartition.GetTokenBucketLimiter(
                PartitionKey(context),
                _ => Bucket(ImportPermitsPerMinute)));
        });
    }

    /// <summary>
    /// The limits the configuration sets, or the defaults where it sets none.
    /// </summary>
    /// <remarks>
    /// A limit of zero or less reads like a way to switch limiting off, and would instead refuse
    /// every request. It stops the API at startup rather than at the first request.
    /// </remarks>
    internal static RateLimitOptions Limits(IConfiguration configuration)
    {
        var limits = configuration.GetSection(RateLimitOptions.Section).Get<RateLimitOptions>() ?? new RateLimitOptions();
        if (limits.PermitsPerMinute <= 0 || limits.AnonymousPermitsPerMinute <= 0)
        {
            throw new InvalidOperationException(
                $"{RateLimitOptions.Section}: every limit must allow at least one request a minute.");
        }
        return limits;
    }

    /// <summary>
    /// A bucket that holds a minute's requests and refills at that rate, a little at a time.
    /// </summary>
    /// <remarks>
    /// It replaced a fixed one-minute window. The window let a minute's requests through at once,
    /// as the bucket does, but once they were spent it refused everything until the minute was
    /// over, and the Retry-After it gave was always the whole minute, however close the end was.
    /// The bucket refills as it goes: a caller who has spent it gets requests back within
    /// seconds, and is told so. Only a caller who keeps above the rate for more than a minute is
    /// refused at all.
    /// <para>
    /// The refill comes in the fewest whole seconds that keep the rate exact, so no rate is
    /// rounded: 600 a minute is 10 every second, 90 is 3 every 2 seconds, 10 is 1 every 6.
    /// </para>
    /// </remarks>
    internal static TokenBucketRateLimiterOptions Bucket(int perMinute)
    {
        var shared = GreatestCommonDivisor(perMinute, 60);
        return new TokenBucketRateLimiterOptions
        {
            TokenLimit = perMinute,
            TokensPerPeriod = perMinute / shared,
            ReplenishmentPeriod = TimeSpan.FromSeconds(60 / shared),
            QueueLimit = 0,
        };
    }

    /// <summary>
    /// A wait as Retry-After's whole seconds, rounded up: a wait under a second would otherwise
    /// read "0", which a client takes as "now".
    /// </summary>
    internal static int RetryAfterSeconds(TimeSpan wait) => Math.Max(1, (int)Math.Ceiling(wait.TotalSeconds));

    private static int GreatestCommonDivisor(int a, int b) => b == 0 ? a : GreatestCommonDivisor(b, a % b);

    /// <summary>
    /// The 429's body: ProblemDetails with a code, like every other refusal, so the client can say
    /// it in the reader's language.
    /// </summary>
    /// <remarks>
    /// Plain text when the caller accepts no JSON, because a refusal it cannot read is worse than
    /// one in English.
    /// </remarks>
    internal static async Task WriteRefusalAsync(HttpContext http, CancellationToken token)
    {
        var error = RequestErrors.TooMany();
        var problem = new ProblemDetails { Status = StatusCodes.Status429TooManyRequests, Detail = error.Detail };
        foreach (var (key, value) in error.Extensions)
        {
            problem.Extensions[key] = value;
        }
        var problems = http.RequestServices.GetRequiredService<IProblemDetailsService>();
        if (!await problems.TryWriteAsync(new ProblemDetailsContext { HttpContext = http, ProblemDetails = problem }))
        {
            await http.Response.WriteAsync(error.Detail, token);
        }
    }

    /// <summary>
    /// Who a limit applies to: the signed-in user, or the remote address when there is no user.
    /// </summary>
    /// <remarks>
    /// Keyed on the user first on purpose. Partitioning on IP alone would put everyone behind one
    /// office NAT or one corporate proxy into a single bucket, so the busiest colleague throttles
    /// the rest - the failure mode that makes people disable rate limiting entirely.
    /// <para>
    /// <b>The unauthenticated bucket applies to anonymous-reachable endpoints only</b>, which in
    /// practice means the OpenAPI document and the health checks. That is a consequence of where
    /// this middleware sits: <c>UseRateLimiter</c> runs AFTER <c>UseAuthentication</c> so that a
    /// user key exists to partition on, which means a request to an authenticated endpoint without
    /// a token is refused with a 401 before it ever reaches the limiter. Measured on the deployed
    /// instance: 80 anonymous calls to an authenticated route produced 80 401s and no 429s, while
    /// 80 to the OpenAPI document produced exactly 60 and 20.
    /// </para>
    /// <para>
    /// That is the intended trade and not an oversight. Moving the limiter earlier would catch
    /// 401 floods at the cost of collapsing every user behind a shared address into one bucket,
    /// and a 401 flood is cheap to serve - a signature check and no database work. Volumetric
    /// protection belongs at the ingress, which is the layer that can drop traffic without
    /// deserializing it at all; this limiter exists to stop a runaway authenticated client, which
    /// is the case where requests are expensive.
    /// </para>
    /// </remarks>
    internal static string PartitionKey(HttpContext context)
    {
        // The bearer handler maps a token's claims onto .NET's names by default, so the subject
        // arrives as the name identifier, not as "sub". Reading "sub" alone found no user in a
        // real token, and every signed-in caller fell into their address's anonymous budget.
        var user = context.User?.Identity?.IsAuthenticated == true
            ? context.User.FindFirst("sub")?.Value
                ?? context.User.FindFirst(ClaimTypes.NameIdentifier)?.Value
                ?? context.User.Identity.Name
            : null;

        return user is not null
            ? "user:" + user
            : "ip:" + (context.Connection.RemoteIpAddress?.ToString() ?? "unknown");
    }

    private static RateLimitPartition<string> PartitionFor(HttpContext context, RateLimitOptions limits)
    {
        var key = PartitionKey(context);
        var authenticated = key.StartsWith("user:", StringComparison.Ordinal);

        // A board drag can fire a handful of requests at once and a page load fans out to
        // several endpoints, so this has to sit well above anything a person generates.
        return RateLimitPartition.GetTokenBucketLimiter(
            key,
            _ => Bucket(authenticated ? limits.PermitsPerMinute : limits.AnonymousPermitsPerMinute));
    }
}
