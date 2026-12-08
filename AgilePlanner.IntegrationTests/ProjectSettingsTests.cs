using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using AgilePlanner.Dtos.Planner;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace AgilePlanner.IntegrationTests;

/// <summary>
/// A project's settings, tab by tab: its details, features, members, workflow, card types,
/// banners, import and export, and deleting it.
/// </summary>
[Collection(nameof(AuthenticatedApiCollection))]
public class ProjectSettingsTests(AuthenticatedApi api)
{
    private readonly Seed _seed = new(api.Admin);

    private static async Task<ILocator> OpenTabAsync(IPage page, ProjectDto project, string tab)
    {
        await page.GotoAsync($"/projects/{project.Id}/settings");
        var main = page.GetByRole(AriaRole.Main);
        await main.GetByRole(AriaRole.Tab, new() { Name = tab, Exact = true }).ClickAsync();
        return main;
    }

    private static ILocator Button(ILocator scope, string name) =>
        scope.GetByRole(AriaRole.Button, new() { Name = name, Exact = true });

    [Fact]
    public async Task AProjectIsRenamedAndDescribed()
    {
        var project = await _seed.ProjectAsync(Seed.ProjectType.Generic);
        var renamed = $"E2E renamed {Seed.Unique()}";
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(AProjectIsRenamedAndDescribed), async page =>
        {
            var main = await OpenTabAsync(page, project, "General");
            await main.GetByLabel("Name").FillAsync(renamed);
            await main.GetByLabel("Description", new() { Exact = true }).FillAsync("What this project is for.");
            await Button(main, "Save details").ClickAsync();

            await Expect(main.GetByRole(AriaRole.Heading, new() { Name = $"{renamed} - settings", Exact = true })).ToBeVisibleAsync();
        });

        var saved = await _seed.GetProjectAsync(project.Id);
        Assert.Equal((renamed, "What this project is for."), (saved.Name, saved.Description));
    }

    /// <summary>
    /// The project's type only chose its starting features; switching one off takes its page out
    /// of the project's navigation.
    /// </summary>
    [Fact]
    public async Task AFeatureSwitchedOffLeavesTheNavigation()
    {
        var project = await _seed.ProjectAsync(Seed.ProjectType.Generic);
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(AFeatureSwitchedOffLeavesTheNavigation), async page =>
        {
            var main = await OpenTabAsync(page, project, "Features");
            var navigation = page.GetByRole(AriaRole.Navigation);
            await Expect(navigation.GetByRole(AriaRole.Link, new() { Name = "Containers", Exact = true })).ToBeVisibleAsync();

            await main.GetByRole(AriaRole.Switch, new() { Name = "Containers" }).ClickAsync();
            await Button(main, "Save features").ClickAsync();

            await Expect(navigation.GetByRole(AriaRole.Link, new() { Name = "Containers", Exact = true })).ToHaveCountAsync(0);
        });

        Assert.False((await _seed.GetProjectAsync(project.Id)).EnableEpics);
    }

    [Fact]
    public async Task AMemberAddedIsOnTheTeam()
    {
        var project = await _seed.ProjectAsync(Seed.ProjectType.Generic);
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(AMemberAddedIsOnTheTeam), async page =>
        {
            var main = await OpenTabAsync(page, project, "Members");
            await main.GetByPlaceholder("Search by name or email").FillAsync("alice");
            await page.GetByRole(AriaRole.Option, new() { NameRegex = new Regex("Alice Nguyen") }).ClickAsync();
            await Button(main, "Add").ClickAsync();
            await Expect(main.GetByRole(AriaRole.Row).Filter(new() { HasText = "Alice Nguyen" })).ToHaveCountAsync(1);

            await page.GotoAsync($"/projects/{project.Id}/team");
            await Expect(page.GetByRole(AriaRole.Main).GetByText("Alice Nguyen")).ToBeVisibleAsync();
        });

        var members = await _seed.SendAsync<ProjectMemberDto[]>(HttpMethod.Get, $"/api/v1/projects/{project.Id}/members");
        Assert.Contains(members, m => m.DisplayName == "Alice Nguyen");
    }

    /// <summary>
    /// A state added to the workflow is one tasks can be in, so a card can be put in it.
    /// </summary>
    [Fact]
    public async Task AWorkflowStateAddedIsOneACardCanBeIn()
    {
        var project = await _seed.ProjectAsync(Seed.ProjectType.Generic);
        var card = await _seed.CardAsync(project, $"Checked {Seed.Unique()}");
        var state = $"QA {Seed.Unique()}";
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(AWorkflowStateAddedIsOneACardCanBeIn), async page =>
        {
            var main = await OpenTabAsync(page, project, "Workflows");
            var field = main.GetByPlaceholder("Add a state (e.g. In Progress)");
            await field.FillAsync(state);
            await Button(main, "Add").ClickAsync();
            await Expect(main.GetByRole(AriaRole.Listitem).Filter(new() { HasText = state })).ToHaveCountAsync(1);

            await page.GotoAsync($"/cards/{card.ProjectKey}-{card.Number}");
            await page.GetByRole(AriaRole.Main).GetByRole(AriaRole.Combobox, new() { Name = "State" }).ClickAsync();
            await Expect(page.GetByRole(AriaRole.Option, new() { Name = state, Exact = true })).ToBeVisibleAsync();
        });
    }

    [Fact]
    public async Task ACustomCardTypeIsOfferedForNewWork()
    {
        var project = await _seed.ProjectAsync(Seed.ProjectType.Generic);
        var type = $"Spike {Seed.Unique()}";
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(ACustomCardTypeIsOfferedForNewWork), async page =>
        {
            var main = await OpenTabAsync(page, project, "Card types");
            await Button(main, "Add a type").ClickAsync();
            var editor = page.GetByRole(AriaRole.Dialog, new() { Name = "New card type" });
            await editor.GetByLabel("Name").FillAsync(type);
            await Button(editor, "Save").ClickAsync();
            await Expect(editor).ToBeHiddenAsync();
            await Expect(main.GetByText(type, new() { Exact = true })).ToBeVisibleAsync();

            await page.GotoAsync($"/projects/{project.Id}");
            await page.GetByRole(AriaRole.Button, new() { Name = "Add a backlog item", Exact = true }).ClickAsync();
            var dialog = page.GetByRole(AriaRole.Dialog, new() { Name = "Add an item" });
            var choice = dialog.GetByRole(AriaRole.Group, new() { Name = "Type" })
                .GetByRole(AriaRole.Button, new() { Name = type, Exact = true });
            await Expect(choice).ToHaveAttributeAsync("aria-pressed", "false");
            await choice.ClickAsync();
            await Expect(choice).ToHaveAttributeAsync("aria-pressed", "true");
        });
    }

    /// <summary>
    /// A project's banner is shown while somebody is in the project, and not elsewhere.
    /// </summary>
    [Fact]
    public async Task AProjectBannerIsShownInTheProject()
    {
        var project = await _seed.ProjectAsync(Seed.ProjectType.Generic);
        var notice = $"Release freeze {Seed.Unique()}";
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(AProjectBannerIsShownInTheProject), async page =>
        {
            var main = await OpenTabAsync(page, project, "Banners");
            await Button(main, "New banner").ClickAsync();
            var dialog = page.GetByRole(AriaRole.Dialog, new() { Name = "New banner" });
            await dialog.GetByLabel("Segment 1", new() { Exact = true }).FillAsync(notice);
            await Button(dialog, "Save").ClickAsync();
            await Expect(dialog).ToBeHiddenAsync();

            await page.GotoAsync($"/projects/{project.Id}/board");
            await Expect(page.GetByText(notice)).ToBeVisibleAsync();

            await page.GotoAsync("/search");
            await Expect(page.GetByRole(AriaRole.Main).GetByRole(AriaRole.Heading, new() { Name = "Search", Exact = true })).ToBeVisibleAsync();
            await Expect(page.GetByText(notice)).ToHaveCountAsync(0);
        });
    }

    /// <summary>
    /// An export carries no project, so one project's tasks import into another; the import says
    /// what it will do before it does it.
    /// </summary>
    [Fact]
    public async Task TasksExportedFromOneProjectImportIntoAnother()
    {
        var source = await _seed.ProjectAsync(Seed.ProjectType.Generic);
        var first = await _seed.CardAsync(source, $"Moved {Seed.Unique()}");
        var second = await _seed.CardAsync(source, $"Moved {Seed.Unique()}");
        var target = await _seed.ProjectAsync(Seed.ProjectType.Generic);
        var browser = await api.BrowserAsync();
        var file = Path.Combine(WebBrowser.ResultsDirectory, $"export-{Seed.Unique()}.json");

        await browser.RunAsync(nameof(TasksExportedFromOneProjectImportIntoAnother), async page =>
        {
            var main = await OpenTabAsync(page, source, "Import & export");
            await Button(main, "Export tasks").ClickAsync();
            var export = page.GetByRole(AriaRole.Dialog);
            await Expect(export).ToContainTextAsync("2 items");
            var download = await page.RunAndWaitForDownloadAsync(() => Button(export, "Export JSON").ClickAsync());
            Directory.CreateDirectory(WebBrowser.ResultsDirectory);
            await download.SaveAsAsync(file);

            main = await OpenTabAsync(page, target, "Import & export");
            await Button(main, "Import tasks").ClickAsync();
            var import = page.GetByRole(AriaRole.Dialog);
            await import.Locator("input[type=file]").SetInputFilesAsync(file);
            await Expect(import).ToContainTextAsync("2 tasks will be created");
            await Button(import, "Import 2 tasks").ClickAsync();

            await Expect(page.GetByText(new Regex("^Imported 2 tasks"))).ToBeVisibleAsync();
        });

        var imported = await _seed.BacklogAsync(target);
        Assert.Equal(
            new[] { first.Title, second.Title }.Order(),
            imported.Select(c => c.Title).Order());
    }

    [Fact]
    public async Task AProjectIsDeletedAfterAConfirmation()
    {
        var project = await _seed.ProjectAsync(Seed.ProjectType.Generic);
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(AProjectIsDeletedAfterAConfirmation), async page =>
        {
            var main = await OpenTabAsync(page, project, "Danger zone");
            await Button(main, "Delete project").ClickAsync();
            await Expect(main.GetByText($"Delete \u201c{project.Name}\u201d and all of its work?")).ToBeVisibleAsync();
            await Button(main, "Delete").ClickAsync();

            await page.WaitForURLAsync(url => new System.Uri(url).AbsolutePath == "/");
        });

        using var response = await api.Admin.GetAsync($"/api/v1/projects/{project.Id}", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}
