using System.Text.RegularExpressions;
using System.Threading.Tasks;
using AgilePlanner.Dtos.Planner;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace AgilePlanner.IntegrationTests;

/// <summary>
/// The dashboard: making a project, marking favorites, a project's figures, and the work assigned
/// to the person signed in.
/// </summary>
[Collection(nameof(AuthenticatedApiCollection))]
public class DashboardTests(AuthenticatedApi api)
{
    private readonly Seed _seed = new(api.Admin);

    /// <summary>
    /// A project in the dashboard's list, named by its key and then its name. Its favorite toggle
    /// and its open link carry the name too, but after a word of their own.
    /// </summary>
    private static ILocator ListedProject(IPage page, ProjectDto project) =>
        page.GetByRole(AriaRole.Button, new()
        {
            NameRegex = new Regex("^" + Regex.Escape(project.Key) + @"\s*" + Regex.Escape(project.Name)),
        });

    [Fact]
    public async Task ANewProjectIsMadeAsTheKindChosenAndOpens()
    {
        var name = $"E2E made {Seed.Unique()}";
        var browser = await api.BrowserAsync();
        long id = 0;

        await browser.RunAsync(nameof(ANewProjectIsMadeAsTheKindChosenAndOpens), async page =>
        {
            await page.GetByRole(AriaRole.Button, new() { Name = "New project", Exact = true }).ClickAsync();
            var dialog = page.GetByRole(AriaRole.Dialog);
            await Expect(dialog.GetByRole(AriaRole.Heading)).ToHaveTextAsync("What kind of project is this?");
            await dialog.GetByText("Scrum", new() { Exact = true }).ClickAsync();
            await dialog.GetByRole(AriaRole.Button, new() { Name = "Next", Exact = true }).ClickAsync();

            // Labelled "Name *": the field is required.
            await dialog.GetByLabel("Name").FillAsync(name);
            await dialog.GetByRole(AriaRole.Button, new() { Name = "Create", Exact = true }).ClickAsync();
            await Expect(dialog).ToBeHiddenAsync();

            // The dashboard selects what it just made.
            var main = page.GetByRole(AriaRole.Main);
            await Expect(main.GetByRole(AriaRole.Heading, new() { Name = name, Exact = true })).ToBeVisibleAsync();

            await main.GetByRole(AriaRole.Link, new() { Name = "Open project", Exact = true }).ClickAsync();
            await Expect(main.GetByRole(AriaRole.Heading, new() { Name = name, Exact = true })).ToBeVisibleAsync();
            var path = new System.Uri(page.Url).AbsolutePath;
            Assert.Matches("^/projects/[0-9]+$", path);
            id = long.Parse(path["/projects/".Length..]);
        });

        var project = await _seed.GetProjectAsync(id);
        Assert.Equal((name, (int)Seed.ProjectType.Scrum), (project.Name, project.Type));
    }

    [Fact]
    public async Task AFavoriteStaysAFavoriteUntilItIsTakenAway()
    {
        var project = await _seed.ProjectAsync();
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(AFavoriteStaysAFavoriteUntilItIsTakenAway), async page =>
        {
            var favorite = page.GetByRole(AriaRole.Button, new() { Name = $"Favorite {project.Name}", Exact = true });
            var unfavorite = page.GetByRole(AriaRole.Button, new() { Name = $"Unfavorite {project.Name}", Exact = true });

            await favorite.ClickAsync();
            await Expect(unfavorite).ToBeVisibleAsync();
            await page.ReloadAsync();
            await Expect(unfavorite).ToBeVisibleAsync();
            Assert.True((await _seed.GetProjectAsync(project.Id)).IsFavorite);

            await unfavorite.ClickAsync();
            await Expect(favorite).ToBeVisibleAsync();
        });

        Assert.False((await _seed.GetProjectAsync(project.Id)).IsFavorite);
    }

    [Fact]
    public async Task AProjectChosenShowsItsOpenAndCompletedWork()
    {
        var project = await _seed.ProjectAsync();
        await _seed.CardAsync(project, $"Open {Seed.Unique()}");
        await _seed.CardAsync(project, $"Open {Seed.Unique()}");
        var done = await _seed.CardAsync(project, $"Done {Seed.Unique()}");
        await _seed.SetStateAsync(done.Id, "Closed");
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(AProjectChosenShowsItsOpenAndCompletedWork), async page =>
        {
            await ListedProject(page, project).ClickAsync();

            var main = page.GetByRole(AriaRole.Main);
            await Expect(main.GetByRole(AriaRole.Heading, new() { Name = project.Name, Exact = true })).ToBeVisibleAsync();
            await Expect(Figure(main, "Open items")).ToHaveTextAsync("2");
            await Expect(Figure(main, "Completed")).ToHaveTextAsync("1");
        });
    }

    /// <summary>
    /// A card on no board is opened where it is planned: the project's planning page.
    /// </summary>
    [Fact]
    public async Task WorkAssignedToMeIsListedAndOpensWhereItIsPlanned()
    {
        var project = await _seed.ProjectAsync();
        var me = await _seed.MeAsync();
        var card = await _seed.CardAsync(project, $"Mine {Seed.Unique()}", c => c.AssignedUserId = me.Id);
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(WorkAssignedToMeIsListedAndOpensWhereItIsPlanned), async page =>
        {
            var mine = page.GetByRole(AriaRole.Button, new() { NameRegex = new Regex(Regex.Escape(card.Title)) });
            await mine.ClickAsync();

            await page.WaitForURLAsync($"**/projects/{project.Id}");
            await Expect(page.GetByRole(AriaRole.Main).GetByText(card.Title)).ToBeVisibleAsync();
        });
    }

    /// <summary>
    /// One of the figures over a project: its caption, and the number under it.
    /// </summary>
    private static ILocator Figure(ILocator main, string caption) =>
        main.GetByText(caption, new() { Exact = true }).Locator("..").GetByRole(AriaRole.Heading);
}
