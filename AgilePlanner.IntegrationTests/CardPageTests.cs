using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using AgilePlanner.Dtos.Planner;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace AgilePlanner.IntegrationTests;

/// <summary>
/// A card's own page, the full editor: everything the board's editor does, and the parts of a
/// card it leaves out (the checklist, links, comments, cloning and deleting).
/// </summary>
[Collection(nameof(AuthenticatedApiCollection))]
public class CardPageTests(AuthenticatedApi api)
{
    private readonly Seed _seed = new(api.Admin);

    private static string Ref(CardDto card) => $"{card.ProjectKey}-{card.Number}";

    /// <summary>
    /// Opens a card's page, and waits for the editor on it to be filled.
    /// </summary>
    private static async Task<ILocator> OpenAsync(IPage page, CardDto card)
    {
        await page.GotoAsync($"/cards/{Ref(card)}");
        var main = page.GetByRole(AriaRole.Main);
        await Expect(main.GetByLabel("Title", new() { Exact = true })).ToHaveValueAsync(card.Title);
        return main;
    }

    /// <summary>
    /// The card's page goes back where it came from once a save or a delete has gone through.
    /// The confirmation closes before that, so it is no sign the change was made.
    /// </summary>
    private static Task LeftTheCardAsync(IPage page) =>
        page.WaitForURLAsync(url => !url.Contains("/cards/"));

    /// <summary>
    /// A card's address is its readable ref; an address by its number is turned into that.
    /// </summary>
    [Fact]
    public async Task ACardsAddressByNumberBecomesItsRef()
    {
        var project = await _seed.ProjectAsync();
        var card = await _seed.CardAsync(project, $"Addressed {Seed.Unique()}");
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(ACardsAddressByNumberBecomesItsRef), async page =>
        {
            await page.GotoAsync($"/cards/{card.Id}");
            await page.WaitForURLAsync($"**/cards/{Ref(card)}");
            await Expect(page.GetByRole(AriaRole.Main).GetByLabel("Title", new() { Exact = true })).ToHaveValueAsync(card.Title);
        });
    }

    [Fact]
    public async Task AChecklistItemIsAddedAndTickedOff()
    {
        var project = await _seed.ProjectAsync();
        var card = await _seed.CardAsync(project, $"Release {Seed.Unique()}");
        var line = $"Write the notes {Seed.Unique()}";
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(AChecklistItemIsAddedAndTickedOff), async page =>
        {
            var main = await OpenAsync(page, card);
            var field = main.GetByPlaceholder("Add an item");
            await field.FillAsync(line);
            await field.PressAsync("Enter");
            await Expect(main.GetByText("0/1 done")).ToBeVisibleAsync();

            // The box shows what the server holds, so it ticks once the change is saved.
            var box = main.GetByRole(AriaRole.Checkbox, new() { Name = line, Exact = true });
            await box.ClickAsync();

            await Expect(box).ToBeCheckedAsync();
            await Expect(main.GetByText("1/1 done")).ToBeVisibleAsync();
        });

        var checklist = await _seed.SendAsync<ChecklistItemDto[]>(HttpMethod.Get, $"/api/v1/cards/{card.Id}/checklist");
        var saved = Assert.Single(checklist);
        Assert.Equal((line, true), (saved.Title, saved.IsDone));
    }

    [Fact]
    public async Task ACommentIsPostedOnTheCard()
    {
        var project = await _seed.ProjectAsync();
        var card = await _seed.CardAsync(project, $"Discussed {Seed.Unique()}");
        var comment = $"A comment {Seed.Unique()}";
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(ACommentIsPostedOnTheCard), async page =>
        {
            var main = await OpenAsync(page, card);
            await Expect(main.GetByText("No comments yet.")).ToBeVisibleAsync();

            await main.GetByPlaceholder(new Regex("^Write a comment")).FillAsync(comment);
            await main.GetByRole(AriaRole.Button, new() { Name = "Post comment", Exact = true }).ClickAsync();

            await Expect(main.GetByText(comment)).ToBeVisibleAsync();
            await Expect(main.GetByText("No comments yet.")).ToHaveCountAsync(0);
        });

        var comments = await _seed.SendAsync<CardCommentDto[]>(HttpMethod.Get, $"/api/v1/comments?cardId={card.Id}");
        Assert.Equal(comment, Assert.Single(comments).Body);
    }

    [Fact]
    public async Task ACardIsLinkedToAnother()
    {
        var project = await _seed.ProjectAsync();
        var card = await _seed.CardAsync(project, $"Blocker {Seed.Unique()}");
        var other = await _seed.CardAsync(project, $"Blocked {Seed.Unique()}");
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(ACardIsLinkedToAnother), async page =>
        {
            var main = await OpenAsync(page, card);
            await Expect(main.GetByText("No linked items.")).ToBeVisibleAsync();

            await main.GetByPlaceholder("Search items by title or ref\u2026").FillAsync(other.Title);
            await page.GetByRole(AriaRole.Option, new() { NameRegex = new Regex(Regex.Escape(other.Title)) }).ClickAsync();
            await main.GetByRole(AriaRole.Button, new() { Name = "Link", Exact = true }).ClickAsync();

            await Expect(main.GetByText(other.Title)).ToBeVisibleAsync();
            await Expect(main.GetByText("No linked items.")).ToHaveCountAsync(0);
        });

        var links = await _seed.SendAsync<CardLinkDto[]>(HttpMethod.Get, $"/api/v1/cardlinks?cardId={card.Id}");
        var link = Assert.Single(links);
        Assert.Equal((card.Id, other.Id), (link.SourceCardId, link.TargetCardId));
    }

    [Fact]
    public async Task ADescriptionIsPreviewedAsMarkdown()
    {
        var project = await _seed.ProjectAsync();
        var card = await _seed.CardAsync(project, $"Described {Seed.Unique()}");
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(ADescriptionIsPreviewedAsMarkdown), async page =>
        {
            var main = await OpenAsync(page, card);
            await main.GetByPlaceholder(new Regex("^Add a detailed description")).FillAsync("Plain, then **strong words**.");
            await main.GetByRole(AriaRole.Group, new() { Name = "Description view mode" })
                .GetByRole(AriaRole.Button, new() { Name = "Preview", Exact = true }).ClickAsync();

            await Expect(main.Locator("strong", new() { HasText = "strong words" })).ToBeVisibleAsync();
        });
    }

    /// <summary>
    /// Closing a card from the editor rather than the board is confirmed on saving, because it
    /// stamps the card complete and moves the reports.
    /// </summary>
    [Fact]
    public async Task ClosingACardFromItsEditorIsConfirmedFirst()
    {
        var project = await _seed.ProjectAsync();
        var card = await _seed.CardAsync(project, $"Finishing {Seed.Unique()}");
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(ClosingACardFromItsEditorIsConfirmedFirst), async page =>
        {
            var main = await OpenAsync(page, card);
            await main.GetByRole(AriaRole.Combobox, new() { Name = "State" }).ClickAsync();
            await page.GetByRole(AriaRole.Option, new() { Name = "Closed", Exact = true }).ClickAsync();
            await main.GetByRole(AriaRole.Button, new() { Name = "Save", Exact = true }).ClickAsync();

            var confirm = page.GetByRole(AriaRole.Dialog, new() { Name = $"Close {Ref(card)}?" });
            await Expect(confirm).ToContainTextAsync("will be marked complete today");
            await confirm.GetByRole(AriaRole.Button, new() { Name = "Close task", Exact = true }).ClickAsync();
            await LeftTheCardAsync(page);
        });

        var saved = await _seed.GetCardAsync(card.Id);
        Assert.Equal("Closed", saved.State);
        Assert.NotNull(saved.CompletedAt);
    }

    [Fact]
    public async Task ACardIsClonedIntoAnotherProjectsBacklog()
    {
        var project = await _seed.ProjectAsync();
        var target = await _seed.ProjectAsync();
        var card = await _seed.CardAsync(project, $"Cloned {Seed.Unique()}", c => c.StoryPoints = 5);
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(ACardIsClonedIntoAnotherProjectsBacklog), async page =>
        {
            var main = await OpenAsync(page, card);
            await main.GetByRole(AriaRole.Button, new() { Name = "Clone", Exact = true }).ClickAsync();

            var dialog = page.GetByRole(AriaRole.Dialog, new() { Name = $"Clone {Ref(card)}" });
            await dialog.GetByRole(AriaRole.Combobox, new() { Name = "Clone into" }).ClickAsync();
            await page.GetByRole(AriaRole.Option, new() { Name = $"{target.Key} \u00b7 {target.Name}", Exact = true }).ClickAsync();
            await dialog.GetByRole(AriaRole.Button, new() { Name = "Clone", Exact = true }).ClickAsync();

            await Expect(page.GetByText($"\"{card.Title}\" cloned to the {target.Key} backlog.")).ToBeVisibleAsync();
        });

        var cloned = await _seed.SendAsync<CardDto[]>(HttpMethod.Get, $"/api/v1/cards?backlogProjectId={target.Id}");
        var copy = Assert.Single(cloned);
        Assert.Equal((card.Title, 5), (copy.Title, copy.StoryPoints));
    }

    [Fact]
    public async Task ADeletedCardIsGoneFromItsProject()
    {
        var project = await _seed.ProjectAsync();
        var card = await _seed.CardAsync(project, $"Deleted {Seed.Unique()}");
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(ADeletedCardIsGoneFromItsProject), async page =>
        {
            var main = await OpenAsync(page, card);
            await main.GetByRole(AriaRole.Button, new() { Name = "Delete", Exact = true }).ClickAsync();

            var confirm = page.GetByRole(AriaRole.Dialog, new() { Name = $"Delete {Ref(card)}?" });
            await Expect(confirm).ToContainTextAsync(card.Title);
            await confirm.GetByRole(AriaRole.Button, new() { Name = "Delete", Exact = true }).ClickAsync();
            await LeftTheCardAsync(page);
        });

        var backlog = await _seed.SendAsync<CardDto[]>(HttpMethod.Get, $"/api/v1/cards?backlogProjectId={project.Id}");
        Assert.DoesNotContain(backlog, c => c.Id == card.Id);
    }
}
