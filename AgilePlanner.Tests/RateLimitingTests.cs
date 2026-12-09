using AgilePlanner.ApiService.Controllers;
using AgilePlanner.ApiService.Resources;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using System.Reflection;
using System.Security.Claims;
using System.Text.Json;
using System.Threading.RateLimiting;

namespace AgilePlanner.Tests;

/// <summary>
/// Request limits: who a limit applies to, and which endpoints carry the strict one.
/// </summary>
/// <remarks>
/// The API had no rate limiting and no body size limits at all
/// (Specs/CodeQualityReview.md A4). What is tested here is not "the limiter works" - that is
/// ASP.NET's code - but the two decisions layered on top of it, because both fail silently.
///
/// A limiter keyed on the wrong thing throttles real users while looking configured, and an
/// attribute that was never applied leaves the expensive endpoint unprotected while the policy
/// exists and reads as though it is in use.
/// </remarks>
public class RateLimitingTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static HttpContext Context(string? userId, string ip = "10.0.0.1")
    {
        var context = new DefaultHttpContext();
        context.Connection.RemoteIpAddress = IPAddress.Parse(ip);
        if (userId is not null)
        {
            context.User = new ClaimsPrincipal(
                new ClaimsIdentity([new Claim("sub", userId)], authenticationType: "test"));
        }
        return context;
    }

    /// <summary>
    /// A signed-in user as the API really sees one: from a token the bearer handler validated,
    /// with its default mapping of claim names. The other cases here build a principal by hand
    /// with a raw "sub" claim, which no real request carries, and so passed while every real
    /// user was keyed by address, sharing one anonymous budget of 60 a minute.
    /// </summary>
    [Fact]
    public async Task A_user_signed_in_with_a_real_token_gets_their_own_budget()
    {
        // The mapping the API's bearer handler applies, unless something turns it off.
        Assert.True(new JwtBearerOptions().MapInboundClaims);
        var key = new SymmetricSecurityKey(Enumerable.Range(1, 32).Select(i => (byte)i).ToArray());
        var handler = new JsonWebTokenHandler { MapInboundClaims = true };
        var token = handler.CreateToken(new SecurityTokenDescriptor
        {
            Claims = new Dictionary<string, object> { ["sub"] = "alice-subject", ["preferred_username"] = "alice" },
            SigningCredentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256),
        });
        var validated = await handler.ValidateTokenAsync(token, new TokenValidationParameters
        {
            IssuerSigningKey = key,
            ValidateIssuer = false,
            ValidateAudience = false,
            ValidateLifetime = false,
        });
        Assert.True(validated.IsValid);
        var context = new DefaultHttpContext { User = new ClaimsPrincipal(validated.ClaimsIdentity) };
        context.Connection.RemoteIpAddress = IPAddress.Parse("203.0.113.7");

        Assert.Equal("user:alice-subject", RateLimiting.PartitionKey(context));
    }

    /// <summary>
    /// The decision that matters most. Partitioning on IP alone puts everyone behind one office
    /// NAT into a single bucket, so the busiest colleague throttles the rest - which is how rate
    /// limiting ends up switched off wholesale rather than tuned.
    /// </summary>
    [Fact]
    public void Two_users_on_one_address_get_their_own_budgets()
    {
        var alice = RateLimiting.PartitionKey(Context("alice", ip: "203.0.113.7"));
        var bob = RateLimiting.PartitionKey(Context("bob", ip: "203.0.113.7"));

        Assert.NotEqual(alice, bob);
    }

    [Fact]
    public void One_user_is_one_budget_across_addresses()
    {
        var office = RateLimiting.PartitionKey(Context("alice", ip: "203.0.113.7"));
        var home = RateLimiting.PartitionKey(Context("alice", ip: "198.51.100.2"));

        Assert.Equal(office, home);
    }

    [Fact]
    public void An_anonymous_caller_falls_back_to_their_address()
    {
        var first = RateLimiting.PartitionKey(Context(null, ip: "203.0.113.7"));
        var second = RateLimiting.PartitionKey(Context(null, ip: "198.51.100.2"));

        Assert.NotEqual(first, second);
        Assert.StartsWith("ip:", first);
    }

    /// <summary>
    /// A signed-in user and an anonymous caller must never share a partition, or one authenticated
    /// user could exhaust the anonymous budget that guards the login path.
    /// </summary>
    [Fact]
    public void An_authenticated_and_an_anonymous_caller_never_share_a_partition()
    {
        var signedIn = RateLimiting.PartitionKey(Context("alice", ip: "203.0.113.7"));
        var anonymous = RateLimiting.PartitionKey(Context(null, ip: "203.0.113.7"));

        Assert.NotEqual(signedIn, anonymous);
    }

    [Fact]
    public void A_caller_with_no_address_still_gets_a_key_rather_than_throwing()
    {
        var context = new DefaultHttpContext(); // no RemoteIpAddress, as in some proxy setups
        Assert.False(string.IsNullOrWhiteSpace(RateLimiting.PartitionKey(context)));
    }

    /// <summary>
    /// The plugin bundles, catalogs and lists the app asks for before anyone signs in are static
    /// files, as open as the SPA's own JavaScript, and are not counted. Counted, a few app loads
    /// from one address spent the allowance for callers with no user, and the app started with no
    /// plugins.
    /// </summary>
    [Fact]
    public void Plugin_assets_are_never_rate_limited()
    {
        var controller = typeof(PluginAssetsController);
        Assert.NotNull(controller.GetCustomAttribute<DisableRateLimitingAttribute>());

        var optedBackIn = controller
            .GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Where(m => m.GetCustomAttribute<EnableRateLimitingAttribute>() is not null)
            .Select(m => m.Name);
        Assert.Empty(optedBackIn);
    }

    /// <summary>
    /// The structural half. The policy and the byte cap can both exist, be correct, and protect
    /// nothing, because applying them is a separate act from defining them.
    /// </summary>
    [Fact]
    public void Both_import_endpoints_carry_the_strict_policy_and_a_body_cap()
    {
        var endpoints = typeof(TaskTransferController)
            .GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Where(m => m.GetCustomAttributes<HttpPostAttribute>()
                .Any(a => a.Template?.StartsWith("import", StringComparison.Ordinal) == true))
            .ToList();

        // A guard that finds no endpoints passes by checking nothing.
        Assert.Equal(2, endpoints.Count);

        foreach (var endpoint in endpoints)
        {
            Assert.True(
                endpoint.GetCustomAttribute<EnableRateLimitingAttribute>()?.PolicyName
                    == RateLimiting.ImportPolicy,
                $"{endpoint.Name} does not opt into the '{RateLimiting.ImportPolicy}' policy.");

            Assert.True(
                endpoint.GetCustomAttribute<RequestSizeLimitAttribute>() is not null,
                $"{endpoint.Name} accepts a body of any size; it reads a whole export document "
                    + "into memory before the item cap can be counted.");
        }
    }

    /// <summary>
    /// Generous on purpose. A limit a real user reaches while working normally is worse than no
    /// limit, because it teaches people the app is broken.
    /// </summary>
    [Fact]
    public void The_import_body_cap_is_far_above_what_the_item_cap_allows()
        => Assert.True(RateLimiting.ImportBodyLimitBytes >= 4 * 1024 * 1024);

    private static IConfiguration Settings(params (string Key, string Value)[] values) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(values.Select(v => new KeyValuePair<string, string?>(v.Key, v.Value)))
            .Build();

    /// <summary>
    /// A deployment that says nothing gets the limits the API has always had, and one that says
    /// something gets what it said, one limit at a time.
    /// </summary>
    [Fact]
    public void The_limits_are_the_defaults_unless_the_configuration_sets_them()
    {
        var defaults = RateLimiting.Limits(Settings());
        Assert.Equal((600, 60), (defaults.PermitsPerMinute, defaults.AnonymousPermitsPerMinute));

        var raised = RateLimiting.Limits(Settings(("RateLimiting:PermitsPerMinute", "60000")));
        Assert.Equal((60000, 60), (raised.PermitsPerMinute, raised.AnonymousPermitsPerMinute));
    }

    /// <summary>
    /// Zero reads like "off" and would refuse every request, so it stops the API at startup.
    /// </summary>
    [Theory]
    [InlineData("RateLimiting:PermitsPerMinute", "0")]
    [InlineData("RateLimiting:AnonymousPermitsPerMinute", "-5")]
    public void A_limit_below_one_request_a_minute_stops_the_api_at_startup(string key, string value)
    {
        Assert.Throws<InvalidOperationException>(() => RateLimiting.Limits(Settings((key, value))));
    }

    /// <summary>
    /// A bucket holds a minute's requests, so a page load's burst goes through as it did under the
    /// window, and refills at the rate exactly, in the fewest whole seconds that need no rounding.
    /// </summary>
    [Theory]
    [InlineData(600, 10, 1)]
    [InlineData(90, 3, 2)]
    [InlineData(60, 1, 1)]
    [InlineData(10, 1, 6)]
    [InlineData(7, 7, 60)]
    public void A_bucket_holds_a_minute_and_refills_at_exactly_that_rate(int perMinute, int tokens, int seconds)
    {
        var bucket = RateLimiting.Bucket(perMinute);

        Assert.Equal(perMinute, bucket.TokenLimit);
        Assert.Equal((tokens, TimeSpan.FromSeconds(seconds)), (bucket.TokensPerPeriod, bucket.ReplenishmentPeriod));
        Assert.Equal(perMinute, tokens * 60 / seconds);
        Assert.Equal(0, bucket.QueueLimit);
    }

    /// <summary>
    /// The API's own limiter, as configured: a user who has spent a minute's requests is refused
    /// and told to come back in a second, while another user is untouched. The fixed window this
    /// replaced said 60 seconds however close the minute's end was, and before the limit could be
    /// configured, a minute here was 600 requests whatever the settings said.
    /// </summary>
    [Fact]
    public void A_user_who_spends_the_configured_minute_is_told_to_come_back_in_a_second()
    {
        using var services = new ServiceCollection()
            .AddPlannerRateLimiting(Settings(("RateLimiting:PermitsPerMinute", "120")))
            .BuildServiceProvider();
        var limiter = services.GetRequiredService<IOptions<RateLimiterOptions>>().Value.GlobalLimiter!;
        var alice = Context("alice");

        for (var i = 0; i < 120; i++)
        {
            using var granted = limiter.AttemptAcquire(alice);
            Assert.True(granted.IsAcquired, $"request {i + 1} of a minute's 120 was refused");
        }
        using var refused = limiter.AttemptAcquire(alice);
        using var other = limiter.AttemptAcquire(Context("bob"));

        Assert.False(refused.IsAcquired);
        Assert.True(refused.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter));
        Assert.Equal(1, RateLimiting.RetryAfterSeconds(retryAfter));
        Assert.True(other.IsAcquired);
    }

    [Theory]
    [InlineData(100, 1)]
    [InlineData(1000, 1)]
    [InlineData(1200, 2)]
    [InlineData(6000, 6)]
    public void Retry_after_is_whole_seconds_rounded_up_and_never_zero(int milliseconds, int seconds)
    {
        Assert.Equal(seconds, RateLimiting.RetryAfterSeconds(TimeSpan.FromMilliseconds(milliseconds)));
    }

    /// <summary>
    /// It answered in plain text, the one refusal a client could not read the way it reads the rest.
    /// </summary>
    [Fact]
    public async Task A_refusal_is_problem_details_with_its_code()
    {
        var http = new DefaultHttpContext
        {
            RequestServices = new ServiceCollection().AddOptions().AddProblemDetails().BuildServiceProvider(),
        };
        http.Response.Body = new MemoryStream();
        http.Response.StatusCode = StatusCodes.Status429TooManyRequests;

        await RateLimiting.WriteRefusalAsync(http, Ct);

        http.Response.Body.Position = 0;
        using var body = await JsonDocument.ParseAsync(http.Response.Body, cancellationToken: Ct);
        Assert.Equal("requests.tooMany", body.RootElement.GetProperty("code").GetString());
        Assert.Equal(StatusCodes.Status429TooManyRequests, body.RootElement.GetProperty("status").GetInt32());
    }
}
