using System.Threading.Tasks;
using AgilePlanner.Dtos.Planner;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace AgilePlanner.IntegrationTests;

/// <summary>
/// The card editor: a change saves, and a save over somebody else's change is refused with a
/// reason rather than undoing it.
/// </summary>
[Collection(nameof(AuthenticatedApiCollection))]
public class CardEditorTests(AuthenticatedApi api)
{
    private readonly Seed _seed = new(api.Admin);

    /// <summary>
    /// Opens a card from its project's board.
    /// </summary>
    private static async Task<ILocator> OpenAsync(IPage page, ProjectDto project, CardDto card)
    {
        await page.GotoAsync($"/projects/{project.Id}/board");
        await page.GetByRole(AriaRole.Group, new() { Name = "Backlog", Exact = true }).GetByText(card.Title).ClickAsync();
        var editor = page.GetByRole(AriaRole.Dialog);
        await Expect(editor.GetByLabel("Title", new() { Exact = true })).ToHaveValueAsync(card.Title);
        return editor;
    }

    [Fact]
    public async Task AnEditSavesAndTheBoardShowsIt()
    {
        var project = await _seed.ProjectAsync();
        var card = await _seed.CardAsync(project, $"Before {Seed.Unique()}");
        var renamed = $"After {Seed.Unique()}";
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(AnEditSavesAndTheBoardShowsIt), async page =>
        {
            var editor = await OpenAsync(page, project, card);
            await editor.GetByLabel("Title", new() { Exact = true }).FillAsync(renamed);
            await editor.GetByRole(AriaRole.Button, new() { Name = "Save", Exact = true }).ClickAsync();

            await Expect(editor).ToBeHiddenAsync();
            await Expect(page.GetByText(renamed)).ToBeVisibleAsync();
        });

        Assert.Equal(renamed, (await _seed.GetCardAsync(card.Id)).Title);
    }

    /// <summary>
    /// The editor holds the copy it opened. A colleague changes the card meanwhile; saving the old
    /// copy would put their change back, so the save is refused, the edits stay in the form, and
    /// the editor says why.
    /// </summary>
    [Fact]
    public async Task ASaveOverAColleaguesChangeIsRefusedWithTheReason()
    {
        var project = await _seed.ProjectAsync();
        var card = await _seed.CardAsync(project, $"Contested {Seed.Unique()}");
        var mine = $"Mine {Seed.Unique()}";
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(ASaveOverAColleaguesChangeIsRefusedWithTheReason), async page =>
        {
            var editor = await OpenAsync(page, project, card);
            await _seed.SetStateAsync(card.Id, "In Progress");

            await editor.GetByLabel("Title", new() { Exact = true }).FillAsync(mine);
            await editor.GetByRole(AriaRole.Button, new() { Name = "Save", Exact = true }).ClickAsync();

            await Expect(editor.GetByText("This card was changed by somebody else after you opened it")).ToBeVisibleAsync();
            await Expect(editor.GetByLabel("Title", new() { Exact = true })).ToHaveValueAsync(mine);
        });

        var saved = await _seed.GetCardAsync(card.Id);
        Assert.Equal((card.Title, "In Progress"), (saved.Title, saved.State));
    }

    /// <summary>
    /// Closing the editor with edits in it asks before throwing them away, and keeping on editing
    /// keeps them.
    /// </summary>
    [Fact]
    public async Task ClosingWithUnsavedEditsAsksBeforeDiscardingThem()
    {
        var project = await _seed.ProjectAsync();
        var card = await _seed.CardAsync(project, $"Untouched {Seed.Unique()}");
        var unsaved = $"Unsaved {Seed.Unique()}";
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(ClosingWithUnsavedEditsAsksBeforeDiscardingThem), async page =>
        {
            var editor = await OpenAsync(page, project, card);
            await editor.GetByLabel("Title", new() { Exact = true }).FillAsync(unsaved);

            var discard = page.GetByRole(AriaRole.Dialog, new() { Name = "Discard unsaved changes?" });
            await page.Keyboard.PressAsync("Escape");
            await discard.GetByRole(AriaRole.Button, new() { Name = "Keep editing", Exact = true }).ClickAsync();
            await Expect(discard).ToBeHiddenAsync();
            await Expect(editor.GetByLabel("Title", new() { Exact = true })).ToHaveValueAsync(unsaved);

            await editor.GetByRole(AriaRole.Button, new() { Name = "Cancel", Exact = true }).ClickAsync();
            await discard.GetByRole(AriaRole.Button, new() { Name = "Discard", Exact = true }).ClickAsync();
            await Expect(editor).ToBeHiddenAsync();
            await Expect(page.GetByText(card.Title)).ToBeVisibleAsync();
        });

        Assert.Equal(card.Title, (await _seed.GetCardAsync(card.Id)).Title);
    }
}
