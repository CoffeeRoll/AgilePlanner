using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace AgilePlanner.IntegrationTests;

/// <summary>
/// What the app does when the API's rate limiter refuses it: it waits as long as the refusal says
/// and asks again, and when the refusals go on, it says to slow down rather than that the project
/// might not exist.
/// </summary>
/// <remarks>
/// The local stack's limit is far above anything a test reaches (AgilePlanner.AppHost), so the
/// refusal comes from the browser: the project's own request is answered as the limiter answers.
/// </remarks>
[Collection(nameof(AuthenticatedApiCollection))]
public class RateLimitTests(AuthenticatedApi api)
{
    private readonly Seed _seed = new(api.Admin);

    /// <summary>The limiter's refusal, as RateLimiting.WriteRefusalAsync writes it.</summary>
    private static RouteFulfillOptions Refusal => new()
    {
        Status = 429,
        ContentType = "application/problem+json",
        Headers = new Dictionary<string, string>
        {
            ["Retry-After"] = "1",
            // The local stack's API is on another origin than the app, and answers it with these.
            ["Access-Control-Allow-Origin"] = "*",
            ["Access-Control-Expose-Headers"] = "Retry-After",
        },
        Body = """{"status":429,"detail":"Too many requests. Slow down and try again shortly.","code":"requests.tooMany"}""",
    };

    /// <summary>
    /// Answers the project's own request with the limiter's refusal while <paramref name="refuse"/>
    /// says to, and lets everything else through: the browser's CORS check before it, for one.
    /// </summary>
    /// <remarks>
    /// On the context, not the page: the app's service worker sends every API read itself
    /// (vite.config.ts), and a page's routes never see a service worker's requests.
    /// </remarks>
    private static Task RefuseTheProjectAsync(IPage page, long projectId, System.Func<bool> refuse) =>
        page.Context.RouteAsync($"**/api/v1/projects/{projectId}", async route =>
        {
            if (route.Request.Method == "GET" && refuse())
            {
                await route.FulfillAsync(Refusal);
            }
            else
            {
                await route.ContinueAsync();
            }
        });

    /// <summary>
    /// The app waits as long as a refusal's Retry-After says, and on the local stack, as wherever
    /// Cors:AllowedOrigins is set, the app is on another origin than the API: a script there reads
    /// the header only if the API names it.
    /// </summary>
    [Fact]
    public async Task TheApiLetsTheAppReadHowLongToWait()
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/projects");
        request.Headers.Add("Origin", "https://app.example.test");

        using var response = await api.Admin.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.True(response.Headers.TryGetValues("Access-Control-Expose-Headers", out var exposed), "no headers are exposed");
        Assert.Contains("Retry-After", exposed.SelectMany(value => value.Split(',', System.StringSplitOptions.TrimEntries)));
    }

    /// <summary>
    /// A spent allowance refuses several requests in a row, not one: a single refusal the app
    /// survived anyway, when another part of the page asked for the project again on its own.
    /// </summary>
    [Fact]
    public async Task AProjectRefusedThreeTimesRunningIsAskedForAgainAndOpens()
    {
        var project = await _seed.ProjectAsync();
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(AProjectRefusedThreeTimesRunningIsAskedForAgainAndOpens), async page =>
        {
            var asked = 0;
            await RefuseTheProjectAsync(page, project.Id, () => Interlocked.Increment(ref asked) <= 3);

            await page.GotoAsync($"/projects/{project.Id}");

            // Three waits of a second or a little more.
            await Expect(page.GetByRole(AriaRole.Main).GetByRole(AriaRole.Heading, new() { Name = project.Name, Exact = true }))
                .ToBeVisibleAsync(new() { Timeout = 15_000 });
            Assert.True(asked >= 4, $"the project was asked for {asked} time(s), so it was never let through");
        });
    }

    [Fact]
    public async Task AProjectTheLimiterKeepsRefusingSaysToSlowDownAndCanBeAskedForAgain()
    {
        var project = await _seed.ProjectAsync();
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(AProjectTheLimiterKeepsRefusingSaysToSlowDownAndCanBeAskedForAgain), async page =>
        {
            var refusing = 1;
            await RefuseTheProjectAsync(page, project.Id, () => Volatile.Read(ref refusing) == 1);

            await page.GotoAsync($"/projects/{project.Id}");

            // The app waits up to ten seconds for room before it gives up and says why.
            var main = page.GetByRole(AriaRole.Main);
            var alert = main.GetByRole(AriaRole.Alert);
            await Expect(alert).ToContainTextAsync("Too many requests. Slow down and try again shortly.", new() { Timeout = 20_000 });
            await Expect(alert).Not.ToContainTextAsync("may not exist");

            Volatile.Write(ref refusing, 0);
            await alert.GetByRole(AriaRole.Button, new() { Name = "Try again", Exact = true }).ClickAsync();

            await Expect(main.GetByRole(AriaRole.Heading, new() { Name = project.Name, Exact = true })).ToBeVisibleAsync();
        });
    }
}
