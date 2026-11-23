using System;
using System.Linq;
using System.Threading.Tasks;
using AgilePlanner.Dtos.Planner;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace AgilePlanner.IntegrationTests;

/// <summary>
/// The advanced search's builder: filters picked rather than typed, "any of" groups, exclusions,
/// sorting by a column, the choice of columns, paging, and the text the builder stands for.
/// </summary>
/// <remarks>
/// Every search starts from its project, as <c>/search?query=project:KEY</c>, so the results are
/// the test's own cards. Each project holds one task, one bug and one story, named so that their
/// titles sort Alpha, Bravo, Charlie.
/// </remarks>
[Collection(nameof(AuthenticatedApiCollection))]
public class SearchBuilderTests(AuthenticatedApi api)
{
    private readonly Seed _seed = new(api.Admin);

    private sealed record Work(ProjectDto Project, CardDto Task, CardDto Bug, CardDto Story);

    private async Task<Work> WorkAsync()
    {
        var project = await _seed.ProjectAsync(Seed.ProjectType.Generic);
        var task = await _seed.CardAsync(project, $"Charlie task {Seed.Unique()}", c => c.Type = (int)Seed.CardType.Task);
        var bug = await _seed.CardAsync(project, $"Alpha bug {Seed.Unique()}", c => c.Type = (int)Seed.CardType.Bug);
        var story = await _seed.CardAsync(project, $"Bravo story {Seed.Unique()}", c => c.Type = (int)Seed.CardType.Story);
        return new Work(project, task, bug, story);
    }

    private static Task OpenAsync(IPage page, string query) =>
        page.GotoAsync($"/search?query={Uri.EscapeDataString(query)}");

    private static ILocator MainArea(IPage page) => page.GetByRole(AriaRole.Main);

    private static ILocator Button(ILocator scope, string name) =>
        scope.GetByRole(AriaRole.Button, new() { Name = name, Exact = true });

    private static ILocator Filter(IPage page, string label) =>
        Button(MainArea(page), $"Edit filter: {label}");

    /// <summary>
    /// The result rows, not the heading row.
    /// </summary>
    private static ILocator Results(IPage page) =>
        MainArea(page).GetByRole(AriaRole.Table).GetByRole(AriaRole.Row).Filter(new() { HasNot = page.GetByRole(AriaRole.Columnheader) });

    private static async Task ExpectResultsAsync(IPage page, params CardDto[] cards)
    {
        await Expect(MainArea(page).GetByRole(AriaRole.Status)).ToHaveTextAsync(cards.Length == 1 ? "1 result" : $"{cards.Length} results");
        foreach (var card in cards)
        {
            await Expect(Results(page).Filter(new() { HasText = card.Title })).ToHaveCountAsync(1);
        }
    }

    /// <summary>
    /// The filter editor, a dialog named for what it does. A field is chosen, then its values;
    /// Apply adds the filter.
    /// </summary>
    private static async Task ChooseAsync(IPage page, string dialog, string field, string value, bool exclude = false)
    {
        var editor = page.GetByRole(AriaRole.Dialog, new() { Name = dialog });
        var fieldSelect = editor.GetByRole(AriaRole.Combobox, new() { Name = "Field" });
        if (!(await fieldSelect.TextContentAsync() ?? "").Contains(field, StringComparison.Ordinal))
        {
            await fieldSelect.ClickAsync();
            await page.GetByRole(AriaRole.Option, new() { Name = field, Exact = true }).ClickAsync();
        }
        if (value.Length > 0)
        {
            await editor.GetByRole(AriaRole.Combobox, new() { Name = "Values" }).ClickAsync();
            await page.GetByRole(AriaRole.Option, new() { Name = value, Exact = true }).ClickAsync();
        }
        if (exclude)
        {
            await editor.GetByRole(AriaRole.Checkbox, new() { Name = "Exclude what matches" }).CheckAsync();
        }
        await Button(editor, "Apply").ClickAsync();
        await Expect(editor).ToBeHiddenAsync();
    }

    [Fact]
    public async Task AFilterAddedInTheBuilderNarrowsTheResults()
    {
        var work = await WorkAsync();
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(AFilterAddedInTheBuilderNarrowsTheResults), async page =>
        {
            await OpenAsync(page, $"project:{work.Project.Key}");
            await Expect(Filter(page, $"Project: {work.Project.Key}")).ToBeVisibleAsync();
            await ExpectResultsAsync(page, work.Task, work.Bug, work.Story);

            await Button(MainArea(page), "Add filter").ClickAsync();
            await ChooseAsync(page, "Add filter", "Type", "Bug");

            await Expect(Filter(page, "Type: Bug")).ToBeVisibleAsync();
            await ExpectResultsAsync(page, work.Bug);
            // The search is in the address, so it can be shared or bookmarked as it stands.
            Assert.Contains("type:Bug", Uri.UnescapeDataString(page.Url));
        });
    }

    /// <summary>
    /// A filter opens again for editing; excluding turns it into "is not".
    /// </summary>
    [Fact]
    public async Task AFilterEditedToExcludeLeavesTheRest()
    {
        var work = await WorkAsync();
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(AFilterEditedToExcludeLeavesTheRest), async page =>
        {
            await OpenAsync(page, $"project:{work.Project.Key} type:Bug");
            await ExpectResultsAsync(page, work.Bug);

            await Filter(page, "Type: Bug").ClickAsync();
            await ChooseAsync(page, "Edit filter", "Type", "", exclude: true);

            await Expect(Filter(page, "Type is not: Bug")).ToBeVisibleAsync();
            await ExpectResultsAsync(page, work.Task, work.Story);
        });
    }

    [Fact]
    public async Task ARemovedFilterWidensTheSearchAgain()
    {
        var work = await WorkAsync();
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(ARemovedFilterWidensTheSearchAgain), async page =>
        {
            await OpenAsync(page, $"project:{work.Project.Key} type:Bug");
            await ExpectResultsAsync(page, work.Bug);

            await Filter(page, "Type: Bug").ClickAsync();
            await Button(page.GetByRole(AriaRole.Dialog, new() { Name = "Edit filter" }), "Remove").ClickAsync();

            await Expect(Filter(page, "Type: Bug")).ToHaveCountAsync(0);
            await ExpectResultsAsync(page, work.Task, work.Bug, work.Story);
        });
    }

    /// <summary>
    /// An "any of" group matches a card that meets any one of its alternatives.
    /// </summary>
    [Fact]
    public async Task AnAnyOfGroupMatchesEitherOfItsAlternatives()
    {
        var work = await WorkAsync();
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(AnAnyOfGroupMatchesEitherOfItsAlternatives), async page =>
        {
            await OpenAsync(page, $"project:{work.Project.Key}");
            await Button(MainArea(page), "Add \"any of\"").ClickAsync();
            await ChooseAsync(page, "Add filter", "Type", "Bug");

            var group = MainArea(page).GetByRole(AriaRole.Group, new() { Name = "Any of" });
            await Expect(group.GetByRole(AriaRole.Button, new() { Name = "Edit filter: Type: Bug" })).ToBeVisibleAsync();
            await Button(group, "Add alternative").ClickAsync();
            await ChooseAsync(page, "Add filter", "Type", "Story");

            await Expect(group.GetByRole(AriaRole.Button, new() { Name = "Edit filter: Type: Story" })).ToBeVisibleAsync();
            await ExpectResultsAsync(page, work.Bug, work.Story);
        });
    }

    /// <summary>
    /// The builder and the text are two views of one search: what is built shows as text, and
    /// text typed and run shows as filters.
    /// </summary>
    [Fact]
    public async Task TheBuilderAndTheTextAreOneSearch()
    {
        var work = await WorkAsync();
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(TheBuilderAndTheTextAreOneSearch), async page =>
        {
            await OpenAsync(page, $"project:{work.Project.Key}");
            await Button(MainArea(page), "Add filter").ClickAsync();
            await ChooseAsync(page, "Add filter", "Type", "Bug");

            var views = MainArea(page).GetByRole(AriaRole.Group, new() { Name = "Show the advanced search as" });
            await Button(views, "Text").ClickAsync();
            var text = MainArea(page).GetByRole(AriaRole.Combobox, new() { Name = "Search", Exact = true });
            await Expect(text).ToHaveValueAsync($"project:{work.Project.Key} type:Bug");

            await text.FillAsync($"project:{work.Project.Key} type:Story");
            await text.PressAsync("Escape");
            await Button(MainArea(page), "Search").ClickAsync();
            await ExpectResultsAsync(page, work.Story);

            await Button(views, "Builder").ClickAsync();
            await Expect(Filter(page, "Type: Story")).ToBeVisibleAsync();
            await Expect(Filter(page, "Type: Bug")).ToHaveCountAsync(0);
        });
    }

    /// <summary>
    /// A search that cannot be read says why and shows where. It is mended as text: the builder
    /// waits until there is a search to show.
    /// </summary>
    [Fact]
    public async Task ASearchThatCannotBeReadSaysWhyAndIsMendedAsText()
    {
        var work = await WorkAsync();
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(ASearchThatCannotBeReadSaysWhyAndIsMendedAsText), async page =>
        {
            await OpenAsync(page, $"project:{work.Project.Key} type:");
            // The message quotes the search's own word for the field, as it was typed.
            await Expect(MainArea(page).GetByRole(AriaRole.Alert)).ToContainTextAsync("type needs a value after the colon.");
            await Expect(Results(page)).ToHaveCountAsync(0);

            var views = MainArea(page).GetByRole(AriaRole.Group, new() { Name = "Show the advanced search as" });
            await Button(views, "Text").ClickAsync();
            var text = MainArea(page).GetByRole(AriaRole.Combobox, new() { Name = "Search", Exact = true });
            await Expect(text).ToHaveValueAsync($"project:{work.Project.Key} type:");
            await Expect(Button(views, "Builder")).ToBeDisabledAsync();

            await text.FillAsync($"project:{work.Project.Key} type:Bug");
            await text.PressAsync("Escape");
            await Button(MainArea(page), "Search").ClickAsync();

            await ExpectResultsAsync(page, work.Bug);
            await Expect(MainArea(page).GetByRole(AriaRole.Alert)).ToHaveCountAsync(0);
            await Expect(Button(views, "Builder")).ToBeEnabledAsync();
        });
    }

    /// <summary>
    /// A column heading sorts by its column, a second click reverses it, and the sort shows in the
    /// builder, where it is taken away.
    /// </summary>
    [Fact]
    public async Task AColumnSortsTheResultsAndTheBuilderShowsTheSort()
    {
        var work = await WorkAsync();
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(AColumnSortsTheResultsAndTheBuilderShowsTheSort), async page =>
        {
            await OpenAsync(page, $"project:{work.Project.Key}");
            var title = MainArea(page).GetByRole(AriaRole.Columnheader, new() { Name = "Title" });

            await Button(title, "Title").ClickAsync();
            await Expect(title).ToHaveAttributeAsync("aria-sort", "ascending");
            await Expect(MainArea(page).GetByText("Sorted by Title", new() { Exact = true })).ToBeVisibleAsync();
            await ExpectOrderAsync(page, work.Bug, work.Story, work.Task);

            await Button(title, "Title").ClickAsync();
            await Expect(title).ToHaveAttributeAsync("aria-sort", "descending");
            await ExpectOrderAsync(page, work.Task, work.Story, work.Bug);

            await MainArea(page).GetByRole(AriaRole.Img, new() { Name = "Remove the sort" }).ClickAsync();
            await Expect(MainArea(page).GetByText("Sorted by", new() { Exact = false })).ToHaveCountAsync(0);
            await Expect(title).Not.ToHaveAttributeAsync("aria-sort", "descending");
        });
    }

    [Fact]
    public async Task TheColumnsMenuAddsAColumnAndTheDefaultsPutItBack()
    {
        var work = await WorkAsync();
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(TheColumnsMenuAddsAColumnAndTheDefaultsPutItBack), async page =>
        {
            await OpenAsync(page, $"project:{work.Project.Key}");
            var points = MainArea(page).GetByRole(AriaRole.Columnheader, new() { Name = "Points" });
            await Expect(points).ToHaveCountAsync(0);

            await Button(MainArea(page), "Columns").ClickAsync();
            var choice = page.GetByRole(AriaRole.Menuitemcheckbox, new() { Name = "Points" });
            await choice.ClickAsync();
            await Expect(choice).ToBeCheckedAsync();
            await page.Keyboard.PressAsync("Escape");
            await Expect(points).ToBeVisibleAsync();

            await Button(MainArea(page), "Columns").ClickAsync();
            await page.GetByRole(AriaRole.Menuitem, new() { Name = "Default columns" }).ClickAsync();
            await Expect(points).ToHaveCountAsync(0);
        });
    }

    /// <summary>
    /// A search shows its first fifty results, and the rest on request.
    /// </summary>
    [Fact]
    public async Task MoreThanAPageOfResultsShowsTheRestOnRequest()
    {
        var project = await _seed.ProjectAsync(Seed.ProjectType.Generic);
        // One at a time: cards made at once in one project contend for the next number.
        foreach (var i in Enumerable.Range(1, 55))
        {
            await _seed.CardAsync(project, $"Many {i:00} {Seed.Unique()}");
        }
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(MoreThanAPageOfResultsShowsTheRestOnRequest), async page =>
        {
            await OpenAsync(page, $"project:{project.Key}");
            await Expect(MainArea(page).GetByRole(AriaRole.Status)).ToHaveTextAsync("55 results");
            await Expect(Results(page)).ToHaveCountAsync(50);

            await Button(MainArea(page), "Show more (50 of 55)").ClickAsync();

            await Expect(Results(page)).ToHaveCountAsync(55);
            await Expect(MainArea(page).GetByRole(AriaRole.Button, new() { NameRegex = new System.Text.RegularExpressions.Regex("^Show more") }))
                .ToHaveCountAsync(0);
        });
    }

    /// <summary>
    /// The result rows hold these cards, in this order.
    /// </summary>
    private static async Task ExpectOrderAsync(IPage page, params CardDto[] cards)
    {
        await Expect(Results(page)).ToHaveCountAsync(cards.Length);
        for (var i = 0; i < cards.Length; i++)
        {
            await Expect(Results(page).Nth(i)).ToContainTextAsync(cards[i].Title);
        }
    }
}
