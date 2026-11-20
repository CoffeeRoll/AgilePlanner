using System.Threading.Tasks;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace AgilePlanner.IntegrationTests;

/// <summary>
/// The board: a card added in a column lands there, and a card dragged to another column takes
/// that column's state.
/// </summary>
/// <remarks>
/// A board cell is named for its column (a group with the column's name), which is how a screen
/// reader tells one from another and how these find it.
/// </remarks>
[Collection(nameof(AuthenticatedApiCollection))]
public class BoardTests(AuthenticatedApi api)
{
    private readonly Seed _seed = new(api.Admin);

    private static ILocator Cell(IPage page, string column) =>
        page.GetByRole(AriaRole.Group, new() { Name = column, Exact = true });

    [Fact]
    public async Task ACardAddedInAColumnIsShownThereAndStartsInItsState()
    {
        var project = await _seed.ProjectAsync();
        var title = $"Added on the board {Seed.Unique()}";
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(ACardAddedInAColumnIsShownThereAndStartsInItsState), async page =>
        {
            await page.GotoAsync($"/projects/{project.Id}/board");
            var backlog = Cell(page, "Backlog");
            await backlog.GetByRole(AriaRole.Button, new() { Name = "Add a card" }).ClickAsync();

            var dialog = page.GetByRole(AriaRole.Dialog, new() { Name = "Add an item" });
            await dialog.GetByLabel("Title").FillAsync(title);
            await dialog.GetByRole(AriaRole.Button, new() { Name = "Add", Exact = true }).ClickAsync();

            await Expect(dialog).ToBeHiddenAsync();
            await Expect(backlog.GetByText(title)).ToBeVisibleAsync();
        });
    }

    [Fact]
    public async Task ACardDraggedToAnotherColumnTakesItsState()
    {
        var project = await _seed.ProjectAsync();
        var card = await _seed.CardAsync(project, $"Dragged {Seed.Unique()}");
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(ACardDraggedToAnotherColumnTakesItsState), async page =>
        {
            await page.GotoAsync($"/projects/{project.Id}/board");
            var inBacklog = Cell(page, "Backlog").GetByText(card.Title);
            await Expect(inBacklog).ToBeVisibleAsync();

            await inBacklog.DragToAsync(Cell(page, "In Progress"));

            await Expect(Cell(page, "In Progress").GetByText(card.Title)).ToBeVisibleAsync();
            await Expect(Cell(page, "Backlog").GetByText(card.Title)).ToHaveCountAsync(0);
        });

        Assert.Equal("In Progress", (await _seed.GetCardAsync(card.Id)).State);
    }
}
