using System.Threading.Tasks;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;
using Account = AgilePlanner.IntegrationTests.WebBrowser.Account;

namespace AgilePlanner.IntegrationTests;

/// <summary>
/// What people other than the administrator can see and do: the pages hold back what the API
/// would refuse, and say so instead of failing.
/// </summary>
/// <remarks>
/// These sign in as the ordinary accounts the identity provisioner seeds for local stacks. The
/// administrator makes each project and shares it, through the API.
/// </remarks>
[Collection(nameof(AuthenticatedApiCollection))]
public class PermissionsTests(AuthenticatedApi api)
{
    private const int MemberRole = 0;
    private const int ObserverRole = 2;

    private readonly Seed _seed = new(api.Admin);

    private static ILocator AddCard(IPage page) =>
        page.GetByRole(AriaRole.Button, new() { Name = "Add a card" });

    [Fact]
    public async Task OnlyASystemAdministratorHasSystemSettings()
    {
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(OnlyASystemAdministratorHasSystemSettings), async page =>
        {
            await Expect(page.GetByRole(AriaRole.Link, new() { Name = "System settings" })).ToHaveCountAsync(0);

            await page.GotoAsync("/system");
            await Expect(page.GetByText("System settings are only available to system administrators.")).ToBeVisibleAsync();
        }, Account.Member);
    }

    /// <summary>
    /// A project for its members only is not listed for anyone else, and its address tells them it
    /// cannot be opened rather than loading for good.
    /// </summary>
    [Fact]
    public async Task AProjectForItsMembersOnlyIsClosedToOthers()
    {
        var project = await _seed.ProjectAsync(Seed.ProjectType.Generic);
        await _seed.MembersOnlyAsync(project);
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(AProjectForItsMembersOnlyIsClosedToOthers), async page =>
        {
            await Expect(page.GetByRole(AriaRole.Main).GetByText(project.Name)).ToHaveCountAsync(0);

            foreach (var path in new[] { "", "/board", "/settings" })
            {
                await page.GotoAsync($"/projects/{project.Id}{path}");
                await Expect(page.GetByRole(AriaRole.Main).GetByRole(AriaRole.Alert))
                    .ToHaveTextAsync("This project couldn't be loaded - it may not exist, or you may not have access.");
            }
        }, Account.Bob);
    }

    /// <summary>
    /// A project open to everyone can be read by someone not on it, and nothing more.
    /// </summary>
    [Fact]
    public async Task AnOpenProjectIsReadOnlyToSomeoneNotOnIt()
    {
        var project = await _seed.ProjectAsync();
        var card = await _seed.CardAsync(project, $"Look but do not touch {Seed.Unique()}");
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(AnOpenProjectIsReadOnlyToSomeoneNotOnIt), async page =>
        {
            await page.GotoAsync($"/projects/{project.Id}/board");
            await Expect(page.GetByRole(AriaRole.Group, new() { Name = "Backlog", Exact = true }).GetByText(card.Title))
                .ToBeVisibleAsync();
            await Expect(AddCard(page)).ToHaveCountAsync(0);

            await page.GetByText(card.Title).ClickAsync();
            var editor = page.GetByRole(AriaRole.Dialog);
            await Expect(editor.GetByText("Read-only - only project members can make changes here.")).ToBeVisibleAsync();
            await Expect(editor.GetByRole(AriaRole.Button, new() { Name = "Save", Exact = true })).ToBeDisabledAsync();
            await Expect(editor.GetByRole(AriaRole.Button, new() { Name = "Delete", Exact = true })).ToBeDisabledAsync();
        }, Account.Bob);
    }

    [Fact]
    public async Task AnObserverSeesThePlanButCannotChangeIt()
    {
        var project = await _seed.ProjectAsync(Seed.ProjectType.Scrum);
        await _seed.MembersOnlyAsync(project);
        await _seed.AddMemberAsync(project, Account.Alice, ObserverRole);
        var card = await _seed.CardAsync(project, $"Observed {Seed.Unique()}");
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(AnObserverSeesThePlanButCannotChangeIt), async page =>
        {
            await page.GotoAsync($"/projects/{project.Id}");
            await Expect(page.GetByRole(AriaRole.Group, new() { Name = "Backlog", Exact = true }).GetByText(card.Title))
                .ToBeVisibleAsync();
            await Expect(page.GetByRole(AriaRole.Button, new() { Name = "Add a backlog item" })).ToHaveCountAsync(0);
            await Expect(page.GetByPlaceholder("New sprint name")).ToHaveCountAsync(0);

            await page.GotoAsync($"/projects/{project.Id}/board");
            await Expect(page.GetByText(card.Title)).ToBeVisibleAsync();
            await Expect(AddCard(page)).ToHaveCountAsync(0);
        }, Account.Alice);
    }

    /// <summary>
    /// A member does the work: adds a card on the board. Configuring the project is for its
    /// admins.
    /// </summary>
    [Fact]
    public async Task AMemberAddsWorkButLeavesTheSettingsToAdmins()
    {
        var project = await _seed.ProjectAsync();
        await _seed.MembersOnlyAsync(project);
        await _seed.AddMemberAsync(project, Account.Alice, MemberRole);
        var title = $"Added by a member {Seed.Unique()}";
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(AMemberAddsWorkButLeavesTheSettingsToAdmins), async page =>
        {
            await page.GotoAsync($"/projects/{project.Id}/board");
            var backlog = page.GetByRole(AriaRole.Group, new() { Name = "Backlog", Exact = true });
            await backlog.GetByRole(AriaRole.Button, new() { Name = "Add a card" }).ClickAsync();
            var dialog = page.GetByRole(AriaRole.Dialog, new() { Name = "Add an item" });
            await dialog.GetByLabel("Title").FillAsync(title);
            await dialog.GetByRole(AriaRole.Button, new() { Name = "Add", Exact = true }).ClickAsync();
            await Expect(backlog.GetByText(title)).ToBeVisibleAsync();
            await Expect(page.GetByRole(AriaRole.Button, new() { Name = "Column", Exact = true })).ToHaveCountAsync(0);

            await page.GotoAsync($"/projects/{project.Id}/settings");
            await Expect(page.GetByText("Only a project admin can configure boards and manage members.")).ToBeVisibleAsync();
        }, Account.Alice);
    }
}
