using System.Net.Http;
using System.Threading.Tasks;
using AgilePlanner.Dtos.Planner;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace AgilePlanner.IntegrationTests;

/// <summary>
/// Requirements: what must be built, written on a page of their own, and linked to the work that
/// builds them.
/// </summary>
[Collection(nameof(AuthenticatedApiCollection))]
public class RequirementsTests(AuthenticatedApi api)
{
    private readonly Seed _seed = new(api.Admin);

    private static ILocator Row(IPage page, string title) =>
        page.GetByRole(AriaRole.Row).Filter(new() { HasText = title });

    private static async Task<ILocator> OpenAsync(IPage page, RequirementDto requirement)
    {
        await page.GotoAsync($"/projects/{requirement.ProjectId}/requirements/{requirement.Id}");
        var main = page.GetByRole(AriaRole.Main);
        await Expect(main.GetByLabel("Title", new() { Exact = true })).ToHaveValueAsync(requirement.Title);
        return main;
    }

    [Fact]
    public async Task ARequirementIsCreatedAndOpensInItsEditor()
    {
        var project = await _seed.ProjectAsync(Seed.ProjectType.Generic);
        var title = $"Requirement {Seed.Unique()}";
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(ARequirementIsCreatedAndOpensInItsEditor), async page =>
        {
            await page.GotoAsync($"/projects/{project.Id}/requirements");
            await page.GetByRole(AriaRole.Button, new() { Name = "New requirement", Exact = true }).ClickAsync();
            var dialog = page.GetByRole(AriaRole.Dialog, new() { Name = "New requirement" });
            await dialog.GetByLabel("Title").FillAsync(title);
            await dialog.GetByRole(AriaRole.Button, new() { Name = "Create", Exact = true }).ClickAsync();

            await page.WaitForURLAsync(new System.Text.RegularExpressions.Regex($"/projects/{project.Id}/requirements/[0-9]+$"));
            var main = page.GetByRole(AriaRole.Main);
            await Expect(main.GetByLabel("Title", new() { Exact = true })).ToHaveValueAsync(title);
            await Expect(main.GetByText("REQ-1", new() { Exact = true })).ToBeVisibleAsync();
        });

        var saved = await _seed.SendAsync<RequirementDto[]>(HttpMethod.Get, $"/api/v1/requirements?projectId={project.Id}");
        Assert.Equal((title, "draft"), (Assert.Single(saved).Title, saved[0].Status));
    }

    [Fact]
    public async Task ARequirementsStatusAndDescriptionAreSaved()
    {
        var project = await _seed.ProjectAsync(Seed.ProjectType.Generic);
        var requirement = await _seed.RequirementAsync(project, $"Requirement {Seed.Unique()}");
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(ARequirementsStatusAndDescriptionAreSaved), async page =>
        {
            var main = await OpenAsync(page, requirement);
            await main.GetByRole(AriaRole.Combobox, new() { Name = "Status" }).ClickAsync();
            await page.GetByRole(AriaRole.Option, new() { Name = "Approved", Exact = true }).ClickAsync();
            await main.GetByLabel("Description & acceptance criteria (markdown)").FillAsync("Must do the thing.");
            await Expect(main.GetByText("Unsaved changes")).ToBeVisibleAsync();
            await main.GetByRole(AriaRole.Button, new() { Name = "Save", Exact = true }).ClickAsync();
            await Expect(main.GetByText("Unsaved changes")).ToHaveCountAsync(0);

            // A requirement with a description reopens showing it rendered.
            await page.ReloadAsync();
            await Expect(main.GetByText("Must do the thing.")).ToBeVisibleAsync();
        });

        var saved = await _seed.GetRequirementAsync(requirement.Id);
        Assert.Equal(("approved", "Must do the thing."), (saved.Status, saved.Body));
    }

    [Fact]
    public async Task TheListIsFilteredByStatus()
    {
        var project = await _seed.ProjectAsync(Seed.ProjectType.Generic);
        var draft = await _seed.RequirementAsync(project, $"Draft {Seed.Unique()}");
        var approved = await _seed.RequirementAsync(project, $"Approved {Seed.Unique()}", "approved");
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(TheListIsFilteredByStatus), async page =>
        {
            await page.GotoAsync($"/projects/{project.Id}/requirements");
            await page.GetByRole(AriaRole.Button, new() { Name = "Table view", Exact = true }).ClickAsync();
            await Expect(Row(page, draft.Title)).ToContainTextAsync("Draft");
            await Expect(Row(page, approved.Title)).ToContainTextAsync("Approved");

            await page.GetByRole(AriaRole.Combobox, new() { Name = "Status" }).ClickAsync();
            await page.GetByRole(AriaRole.Option, new() { Name = "Approved", Exact = true }).ClickAsync();

            await Expect(Row(page, approved.Title)).ToHaveCountAsync(1);
            await Expect(Row(page, draft.Title)).ToHaveCountAsync(0);
        });
    }

    /// <summary>
    /// A requirement links to the work that builds it, by the work item's ref.
    /// </summary>
    [Fact]
    public async Task AWorkItemIsReferencedFromARequirement()
    {
        var project = await _seed.ProjectAsync(Seed.ProjectType.Generic);
        var card = await _seed.CardAsync(project, $"Builds it {Seed.Unique()}");
        var requirement = await _seed.RequirementAsync(project, $"Requirement {Seed.Unique()}");
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(AWorkItemIsReferencedFromARequirement), async page =>
        {
            var main = await OpenAsync(page, requirement);
            await main.GetByPlaceholder("Search work items, requirements, Gitea, wiki - or paste any URL\u2026")
                .FillAsync($"{card.ProjectKey}-{card.Number}");
            await main.GetByRole(AriaRole.Button, new() { Name = "Add reference", Exact = true }).ClickAsync();

            await Expect(main.GetByText(card.Title)).ToBeVisibleAsync();
        });

        // The count is given in the list, which filters on it.
        var listed = await _seed.SendAsync<RequirementDto[]>(HttpMethod.Get, $"/api/v1/requirements?projectId={project.Id}");
        Assert.Equal(1, Assert.Single(listed).LinkCount);
    }

    [Fact]
    public async Task ARequirementIsDeleted()
    {
        var project = await _seed.ProjectAsync(Seed.ProjectType.Generic);
        var requirement = await _seed.RequirementAsync(project, $"Requirement {Seed.Unique()}");
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(ARequirementIsDeleted), async page =>
        {
            var main = await OpenAsync(page, requirement);
            await main.GetByRole(AriaRole.Button, new() { Name = "Delete", Exact = true }).ClickAsync();
            var confirm = page.GetByRole(AriaRole.Dialog, new() { Name = "Delete requirement?" });
            await Expect(confirm).ToContainTextAsync(requirement.Title);
            await confirm.GetByRole(AriaRole.Button, new() { Name = "Delete", Exact = true }).ClickAsync();

            await page.WaitForURLAsync($"**/projects/{project.Id}/requirements");
        });

        var left = await _seed.SendAsync<RequirementDto[]>(HttpMethod.Get, $"/api/v1/requirements?projectId={project.Id}");
        Assert.Empty(left);
    }

    [Fact]
    public async Task LeavingWithUnsavedEditsAsksFirst()
    {
        var project = await _seed.ProjectAsync(Seed.ProjectType.Generic);
        var requirement = await _seed.RequirementAsync(project, $"Requirement {Seed.Unique()}");
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(LeavingWithUnsavedEditsAsksFirst), async page =>
        {
            var main = await OpenAsync(page, requirement);
            await main.GetByLabel("Title", new() { Exact = true }).FillAsync($"Unsaved {Seed.Unique()}");
            await main.GetByRole(AriaRole.Button, new() { Name = "Requirements", Exact = true }).ClickAsync();

            var discard = page.GetByRole(AriaRole.Dialog, new() { Name = "Discard unsaved changes?" });
            await discard.GetByRole(AriaRole.Button, new() { Name = "Keep editing", Exact = true }).ClickAsync();
            await Expect(discard).ToBeHiddenAsync();
            Assert.EndsWith($"/requirements/{requirement.Id}", page.Url);

            await main.GetByRole(AriaRole.Button, new() { Name = "Requirements", Exact = true }).ClickAsync();
            await discard.GetByRole(AriaRole.Button, new() { Name = "Discard", Exact = true }).ClickAsync();
            await page.WaitForURLAsync($"**/projects/{project.Id}/requirements");
        });

        Assert.Equal(requirement.Title, (await _seed.GetRequirementAsync(requirement.Id)).Title);
    }
}
