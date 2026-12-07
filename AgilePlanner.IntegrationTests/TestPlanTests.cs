using System.Linq;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using AgilePlanner.Dtos.Planner;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace AgilePlanner.IntegrationTests;

/// <summary>
/// Test plans: steps written once, then run, with every step's outcome recorded.
/// </summary>
[Collection(nameof(AuthenticatedApiCollection))]
public class TestPlanTests(AuthenticatedApi api)
{
    private readonly Seed _seed = new(api.Admin);

    [Fact]
    public async Task APlanIsCreatedAndGivenItsSteps()
    {
        var project = await _seed.ProjectAsync(Seed.ProjectType.Generic);
        var title = $"Plan {Seed.Unique()}";
        var browser = await api.BrowserAsync();
        long id = 0;

        await browser.RunAsync(nameof(APlanIsCreatedAndGivenItsSteps), async page =>
        {
            await page.GotoAsync($"/projects/{project.Id}/testplans");
            await page.GetByRole(AriaRole.Button, new() { Name = "New test plan", Exact = true }).ClickAsync();
            var dialog = page.GetByRole(AriaRole.Dialog, new() { Name = "New test plan" });
            await dialog.GetByLabel("Title").FillAsync(title);
            await dialog.GetByRole(AriaRole.Button, new() { Name = "Create", Exact = true }).ClickAsync();
            await page.WaitForURLAsync(new Regex($"/projects/{project.Id}/testplans/[0-9]+$"));
            id = long.Parse(page.Url[(page.Url.LastIndexOf('/') + 1)..]);

            var main = page.GetByRole(AriaRole.Main);
            await main.GetByRole(AriaRole.Button, new() { Name = "Add step", Exact = true }).ClickAsync();
            await main.GetByPlaceholder("What to do").Last.FillAsync("Open the settings");
            await main.GetByPlaceholder("What should happen").Last.FillAsync("They open");
            await main.GetByRole(AriaRole.Button, new() { Name = "Add step", Exact = true }).ClickAsync();
            await main.GetByPlaceholder("What to do").Last.FillAsync("Change the language");
            await main.GetByPlaceholder("What should happen").Last.FillAsync("The page is in it");
            await main.GetByRole(AriaRole.Button, new() { Name = "Save", Exact = true }).ClickAsync();
            await Expect(main.GetByRole(AriaRole.Button, new() { Name = "Run", Exact = true })).ToBeEnabledAsync();

            await page.ReloadAsync();
            await Expect(main.GetByPlaceholder("What to do")).ToHaveCountAsync(2);
            await Expect(main.GetByPlaceholder("What to do").Last).ToHaveValueAsync("Change the language");
        });

        var plan = await _seed.GetTestPlanAsync(id);
        Assert.Equal(title, plan.Title);
        Assert.Equal(
            [("Open the settings", "They open"), ("Change the language", "The page is in it")],
            plan.Steps!.OrderBy(s => s.Position).Select(s => (s.Description, s.ExpectedResult)));
    }

    /// <summary>
    /// A run takes a copy of the plan's steps; each gets its outcome, and the run its overall
    /// result, which finishes it.
    /// </summary>
    [Fact]
    public async Task ARunRecordsEachStepAndTheOverallResult()
    {
        var project = await _seed.ProjectAsync(Seed.ProjectType.Generic);
        var plan = await _seed.TestPlanAsync(project, $"Plan {Seed.Unique()}",
            ("Open the app", "It opens"), ("Sign in", "Signed in"));
        var browser = await api.BrowserAsync();
        long runId = 0;

        await browser.RunAsync(nameof(ARunRecordsEachStepAndTheOverallResult), async page =>
        {
            await page.GotoAsync($"/projects/{project.Id}/testplans/{plan.Id}");
            await page.GetByRole(AriaRole.Main).GetByRole(AriaRole.Button, new() { Name = "Run", Exact = true }).ClickAsync();
            await page.WaitForURLAsync(new Regex($"/projects/{project.Id}/testruns/[0-9]+$"));
            runId = long.Parse(page.Url[(page.Url.LastIndexOf('/') + 1)..]);

            var main = page.GetByRole(AriaRole.Main);
            await Expect(main.GetByText("2 pending")).ToBeVisibleAsync();
            await ChooseAsync(page, main.GetByRole(AriaRole.Combobox, new() { Name = "Step 1 result" }), "Passed");
            await ChooseAsync(page, main.GetByRole(AriaRole.Combobox, new() { Name = "Step 2 result" }), "Failed");
            await main.GetByPlaceholder("Actual result / notes").Last.FillAsync("The form never appeared");

            await ChooseAsync(page, main.GetByRole(AriaRole.Combobox, new() { Name = "Status" }), "Failed");
            await main.GetByLabel("Run notes (optional)").FillAsync("Sign-in is broken");
            await main.GetByRole(AriaRole.Button, new() { Name = "Save result", Exact = true }).ClickAsync();

            await Expect(main.GetByText(new Regex("^This run finished .* and can no longer be edited"))).ToBeVisibleAsync();
        });

        var run = await _seed.SendAsync<TestRunDto>(HttpMethod.Get, $"/api/v1/testruns/{runId}");
        Assert.Equal(("failed", "Sign-in is broken"), (run.Status, run.Notes));
        Assert.NotNull(run.CompletedAt);
        Assert.Equal(
            [("passed", null), ("failed", "The form never appeared")],
            run.Steps!.OrderBy(s => s.Position).Select(s => (s.Status, s.Notes)));
    }

    /// <summary>
    /// An overall result chosen but not yet saved survives a step's save. Saving a step refetches
    /// the run, and that once put the result and notes back to the saved ones, leaving nothing to
    /// save.
    /// </summary>
    [Fact]
    public async Task AStepsSaveKeepsTheOverallResultBeingWritten()
    {
        var project = await _seed.ProjectAsync(Seed.ProjectType.Generic);
        var plan = await _seed.TestPlanAsync(project, $"Plan {Seed.Unique()}", ("Open the app", "It opens"));
        var run = await _seed.SendAsync<TestRunDto>(HttpMethod.Post, "/api/v1/testruns", new CreateTestRunDto { TestPlanId = plan.Id });
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(AStepsSaveKeepsTheOverallResultBeingWritten), async page =>
        {
            // The step's save is held until the overall result is written, then let through.
            var held = new TaskCompletionSource();
            await page.RouteAsync("**/api/v1/testruns/steps/**", async route =>
            {
                await held.Task;
                await route.ContinueAsync();
            });
            await page.GotoAsync($"/projects/{project.Id}/testruns/{run.Id}");

            var main = page.GetByRole(AriaRole.Main);
            var status = main.GetByRole(AriaRole.Combobox, new() { Name = "Status" });
            await ChooseAsync(page, main.GetByRole(AriaRole.Combobox, new() { Name = "Step 1 result" }), "Passed");
            await ChooseAsync(page, status, "Failed");
            await main.GetByLabel("Run notes (optional)").FillAsync("Sign-in is broken");
            held.SetResult();

            await Expect(main.GetByText("1 passed")).ToBeVisibleAsync();
            await Expect(status).ToHaveTextAsync("Failed");
            await Expect(main.GetByLabel("Run notes (optional)")).ToHaveValueAsync("Sign-in is broken");
            await Expect(main.GetByRole(AriaRole.Button, new() { Name = "Save result", Exact = true })).ToBeEnabledAsync();
        });
    }

    [Fact]
    public async Task APlansRunsAreListedWithTheirResults()
    {
        var project = await _seed.ProjectAsync(Seed.ProjectType.Generic);
        var plan = await _seed.TestPlanAsync(project, $"Plan {Seed.Unique()}", ("Open the app", "It opens"));
        var run = await _seed.SendAsync<TestRunDto>(HttpMethod.Post, "/api/v1/testruns", new CreateTestRunDto { TestPlanId = plan.Id });
        await _seed.SendAsync(HttpMethod.Put, $"/api/v1/testruns/{run.Id}", new UpdateTestRunDto { Status = "passed" });
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(APlansRunsAreListedWithTheirResults), async page =>
        {
            await page.GotoAsync($"/projects/{project.Id}/testplans/{plan.Id}/runs");

            var row = page.GetByRole(AriaRole.Row).Filter(new() { HasText = run.RefCode });
            await Expect(row).ToContainTextAsync("Passed");
        });
    }

    private static async Task ChooseAsync(IPage page, ILocator select, string option)
    {
        await select.ClickAsync();
        await page.GetByRole(AriaRole.Option, new() { Name = option, Exact = true }).ClickAsync();
        // The menu fades out, and until it is gone it takes the next click.
        await Expect(page.GetByRole(AriaRole.Listbox)).ToBeHiddenAsync();
    }
}
