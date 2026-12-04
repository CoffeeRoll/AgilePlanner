using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using AgilePlanner.Dtos.Account;
using AgilePlanner.Dtos.Planner;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace AgilePlanner.IntegrationTests;

/// <summary>
/// System settings, tab by tab: who may create projects, link types, health, banners, the
/// other apps menu and the card hierarchy.
/// </summary>
/// <remarks>
/// These change the whole instance, and the stack's data outlives a run (a stack started by hand
/// is the one used for development), so every test puts back what it changed, whether it passes
/// or not.
/// </remarks>
[Collection(nameof(AuthenticatedApiCollection))]
public class SystemSettingsTests(AuthenticatedApi api)
{
    private readonly Seed _seed = new(api.Admin);

    private static async Task<ILocator> OpenTabAsync(IPage page, string tab)
    {
        await page.GotoAsync("/system");
        var main = page.GetByRole(AriaRole.Main);
        await main.GetByRole(AriaRole.Tab, new() { Name = tab, Exact = true }).ClickAsync();
        return main;
    }

    private static ILocator Button(ILocator scope, string name) =>
        scope.GetByRole(AriaRole.Button, new() { Name = name, Exact = true });

    /// <summary>
    /// A level added on top of the hierarchy is listed, and one with no types on it can be deleted.
    /// The level is deleted again by the test, since every project shares the hierarchy.
    /// </summary>
    [Fact]
    public async Task AHierarchyLevelIsAddedAndDeleted()
    {
        var name = $"Portfolio {Seed.Unique()}";
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(AHierarchyLevelIsAddedAndDeleted), async page =>
        {
            var main = await OpenTabAsync(page, "Card hierarchy");
            await main.GetByLabel("New level").FillAsync(name);
            await Button(main, "Add").ClickAsync();
            var level = main.GetByRole(AriaRole.Listitem).Filter(new() { HasText = name });
            await Expect(level).ToBeVisibleAsync();

            await Button(level, "Delete level").ClickAsync();
            await Expect(level).ToHaveCountAsync(0);
        });

        var levels = await _seed.SendAsync<HierarchyLevelDto[]>(HttpMethod.Get, "/api/v1/card-levels");
        Assert.DoesNotContain(levels, l => l.Name == name);
    }

    private Task<UserDto> BobAsync() =>
        _seed.SendAsync<UserDto[]>(HttpMethod.Get, "/api/v1/system/users")
            .ContinueWith(t => t.Result.Single(u => u.Username == WebBrowser.Account.Bob.Username));

    [Fact]
    public async Task APermissionToCreateProjectsIsGrantedAndTakenAway()
    {
        var before = await BobAsync();
        var browser = await api.BrowserAsync();
        try
        {
            await browser.RunAsync(nameof(APermissionToCreateProjectsIsGrantedAndTakenAway), async page =>
            {
                var main = await OpenTabAsync(page, "Users");
                var permission = main.GetByRole(AriaRole.Switch, new() { Name = "Bob Ramirez can create projects", Exact = true });
                await Expect(permission).ToBeCheckedAsync(new() { Checked = before.IsProjectCreator });

                await permission.ClickAsync();
                await Expect(permission).ToBeCheckedAsync(new() { Checked = !before.IsProjectCreator });
                await page.ReloadAsync();
                await main.GetByRole(AriaRole.Tab, new() { Name = "Users", Exact = true }).ClickAsync();
                await Expect(permission).ToBeCheckedAsync(new() { Checked = !before.IsProjectCreator });
            });

            Assert.Equal(!before.IsProjectCreator, (await BobAsync()).IsProjectCreator);
        }
        finally
        {
            await _seed.SendAsync(HttpMethod.Put, $"/api/v1/system/users/{before.Id}/permissions",
                new SetUserPermissionsDto { IsProjectCreator = before.IsProjectCreator, IsProgramCreator = before.IsProgramCreator });
        }
    }

    /// <summary>
    /// A link type added here is one every project's cards can be linked by.
    /// </summary>
    [Fact]
    public async Task ALinkTypeAddedIsOfferedWhenLinkingCards()
    {
        var project = await _seed.ProjectAsync();
        var card = await _seed.CardAsync(project, $"Linked {Seed.Unique()}");
        var forward = $"Duplicates {Seed.Unique()}";
        var browser = await api.BrowserAsync();
        try
        {
            await browser.RunAsync(nameof(ALinkTypeAddedIsOfferedWhenLinkingCards), async page =>
            {
                var main = await OpenTabAsync(page, "Link types");
                await main.GetByLabel("Forward label").FillAsync(forward);
                await main.GetByLabel("Reverse label").FillAsync($"Is {forward.ToLowerInvariant()}");
                await Button(main, "Add").ClickAsync();
                await Expect(main.GetByText(forward).First).ToBeVisibleAsync();

                await page.GotoAsync($"/cards/{card.ProjectKey}-{card.Number}");
                await page.GetByRole(AriaRole.Main).GetByRole(AriaRole.Combobox, new() { Name = "Link type" }).ClickAsync();
                await Expect(page.GetByRole(AriaRole.Option, new() { Name = forward }).First).ToBeVisibleAsync();
            });
        }
        finally
        {
            var types = await _seed.SendAsync<LinkTypeDto[]>(HttpMethod.Get, "/api/v1/linktypes");
            foreach (var added in types.Where(t => t.ForwardLabel == forward))
            {
                await _seed.SendAsync(HttpMethod.Delete, $"/api/v1/linktypes/{added.Id}");
            }
        }
    }

    /// <summary>
    /// A link type with a direction can be told to set an order, which is what the dependency
    /// graph checks against the plan.
    /// </summary>
    [Fact]
    public async Task ALinkTypeCanBeMadeToSetAnOrder()
    {
        var forward = $"Feeds {Seed.Unique()}";
        var added = await _seed.SendAsync<LinkTypeDto>(HttpMethod.Post, "/api/v1/linktypes",
            new CreateLinkTypeDto { ForwardLabel = forward, ReverseLabel = $"Is fed by {forward}" });
        var browser = await api.BrowserAsync();
        try
        {
            await browser.RunAsync(nameof(ALinkTypeCanBeMadeToSetAnOrder), async page =>
            {
                var main = await OpenTabAsync(page, "Link types");
                var setsOrder = main.GetByRole(AriaRole.Checkbox, new() { Name = $"{forward} sets an order" });
                await Expect(setsOrder).Not.ToBeCheckedAsync();
                await setsOrder.ClickAsync();
                await Expect(setsOrder).ToBeCheckedAsync();
                // Relates to reads the same both ways, so it has no switch to turn on.
                await Expect(main.GetByRole(AriaRole.Checkbox, new() { Name = "Relates to sets an order" })).ToHaveCountAsync(0);
            });

            var types = await _seed.SendAsync<LinkTypeDto[]>(HttpMethod.Get, "/api/v1/linktypes");
            Assert.True(types.Single(t => t.Id == added.Id).SetsOrder);
        }
        finally
        {
            await _seed.SendAsync(HttpMethod.Delete, $"/api/v1/linktypes/{added.Id}");
        }
    }

    [Fact]
    public async Task SystemHealthShowsTheServiceAndItsChecks()
    {
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(SystemHealthShowsTheServiceAndItsChecks), async page =>
        {
            var main = await OpenTabAsync(page, "System health");
            await Expect(main.GetByText("Service status")).ToBeVisibleAsync();
            await Expect(main.GetByRole(AriaRole.Row).Filter(new() { HasText = "database" })).ToContainTextAsync("Healthy");
        });
    }

    /// <summary>
    /// A system banner is shown above every page, to everyone.
    /// </summary>
    [Fact]
    public async Task ASystemBannerIsShownOnEveryPage()
    {
        var notice = $"Maintenance tonight {Seed.Unique()}";
        var browser = await api.BrowserAsync();
        try
        {
            await browser.RunAsync(nameof(ASystemBannerIsShownOnEveryPage), async page =>
            {
                var main = await OpenTabAsync(page, "Banners");
                await Button(main, "New banner").ClickAsync();
                var dialog = page.GetByRole(AriaRole.Dialog, new() { Name = "New banner" });
                await dialog.GetByLabel("Segment 1", new() { Exact = true }).FillAsync(notice);
                await Button(dialog, "Save").ClickAsync();
                await Expect(dialog).ToBeHiddenAsync();

                foreach (var path in new[] { "/", "/search", "/profile" })
                {
                    await page.GotoAsync(path);
                    await Expect(page.GetByText(notice)).ToBeVisibleAsync();
                }
            });
        }
        finally
        {
            var banners = await _seed.SendAsync<BannerDto[]>(HttpMethod.Get, "/api/v1/banners");
            foreach (var added in banners.Where(b => b.Segments.Any(s => s.Text == notice)))
            {
                await _seed.SendAsync(HttpMethod.Delete, $"/api/v1/banners/{added.Id}");
            }
        }
    }

    /// <summary>
    /// An app added here is in the menu of other apps beside the product's name, for everyone.
    /// </summary>
    [Fact]
    public async Task AnAppAddedIsInTheOtherAppsMenu()
    {
        var before = await _seed.SendAsync<PartnerAppsAdminDto>(HttpMethod.Get, "/api/v1/partner-apps/admin");
        var name = $"Handbook {Seed.Unique()}";
        var browser = await api.BrowserAsync();
        try
        {
            await browser.RunAsync(nameof(AnAppAddedIsInTheOtherAppsMenu), async page =>
            {
                var main = await OpenTabAsync(page, "Other apps");
                await Button(main, "Add app").ClickAsync();
                await main.GetByLabel("Name").Last.FillAsync(name);
                await main.GetByLabel("Address").Last.FillAsync("https://example.com/handbook");
                await Button(main, "Save changes").ClickAsync();
                await Expect(Button(main, "Saved")).ToBeVisibleAsync();

                await page.GetByRole(AriaRole.Button, new() { Name = "Other apps", Exact = true }).ClickAsync();
                await Expect(page.GetByRole(AriaRole.Menuitem, new() { Name = name }).Or(page.GetByRole(AriaRole.Link, new() { Name = name })))
                    .ToBeVisibleAsync();
            });
        }
        finally
        {
            await _seed.SendAsync(HttpMethod.Put, "/api/v1/partner-apps", new SavePartnerAppsDto
            {
                Apps = [.. before.Apps.Select(a => new SavePartnerAppDto { Label = a.Label, Url = a.Url, Provider = a.Provider, Enabled = a.Enabled })],
            });
        }
    }
}
