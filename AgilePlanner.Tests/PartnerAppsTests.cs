using AgilePlanner.ApiService.Resources;
using AgilePlanner.DataAccess.PlannerContext.Data;
using AgilePlanner.DataAccess.PlannerContext.Entities.Account;
using AgilePlanner.Dtos.Account;
using Microsoft.Extensions.Configuration;

namespace AgilePlanner.Tests;

/// <summary>
/// The partner-apps menu (AP-25), and the one idea it turns on.
/// </summary>
/// <remarks>
/// An entry points at a partner app in one of two ways: a url somebody TYPED, or a provider the
/// DEPLOYMENT configures. The second exists because the chart already supplies the public address
/// of every companion it stands up, so asking an administrator to retype one is asking them to
/// maintain a copy that rots the next time a hostname changes. Most of what follows is about the
/// seam between those two: which wins, what happens when a provider stops being configured, and
/// what a reader is allowed to be shown.
///
/// The other half is that an administrator sets these for EVERY user, so the url lands in an href
/// on every page. That makes the address validation the same kind of boundary the banner colours
/// were, and it is fed the same sort of things it must refuse.
/// </remarks>
public class PartnerAppsTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>
    /// A store over an isolated database, with whichever providers the "deployment" configures.
    /// </summary>
    private static (PartnerAppsStore Store, ApplicationDbContext Db) NewStore(
        string name, params (string Provider, string Url)[] providers)
    {
        var db = InMemoryDb.NewContext(name);
        var settings = providers.ToDictionary(
            p => $"ResourceProviders:{p.Provider}:PublicUrl",
            p => (string?)p.Url);
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        return (new PartnerAppsStore(db, configuration, TestMapper.Instance), db);
    }

    private static SavePartnerAppsDto Save(params SavePartnerAppDto[] apps) => new() { Apps = [.. apps] };

    private static SavePartnerAppDto Literal(string label, string url, bool enabled = true) =>
        new() { Label = label, Url = url, Enabled = enabled };

    private static SavePartnerAppDto FromDeployment(string label, string provider, bool enabled = true) =>
        new() { Label = label, Provider = provider, Enabled = enabled };

    // ------------------------------------------------------------- resolution

    [Fact]
    public async Task AProviderEntryTakesItsAddressFromTheDeployment()
    {
        // The whole point of provider entries: nobody typed this url, so nobody has to retype it
        // when the deployment moves.
        var (store, _) = NewStore(nameof(AProviderEntryTakesItsAddressFromTheDeployment),
            ("Gitea", "https://gitea.example.test"));

        Assert.Null(await store.SaveAsync(Save(FromDeployment("Source control", "Gitea")), "admin", Ct));

        var visible = await store.ReadVisibleAsync(Ct);
        Assert.Equal("https://gitea.example.test", visible.Single().Url);
    }

    [Fact]
    public async Task AProviderEntryFollowsTheDeploymentWhenItsAddressChanges()
    {
        // The behaviour a typed copy cannot have. The same stored entry, read against a deployment
        // that now answers somewhere else, points at the new place.
        var name = nameof(AProviderEntryFollowsTheDeploymentWhenItsAddressChanges);
        var (before, db) = NewStore(name, ("Gitea", "https://old.example.test"));
        await before.SaveAsync(Save(FromDeployment("Source control", "Gitea")), "admin", Ct);

        var moved = new PartnerAppsStore(db, new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ResourceProviders:Gitea:PublicUrl"] = "https://new.example.test",
            }).Build(), TestMapper.Instance);

        Assert.Equal("https://new.example.test", (await moved.ReadVisibleAsync(Ct)).Single().Url);
    }

    [Fact]
    public async Task AProviderTheDeploymentStoppedConfiguringIsHiddenAndExplained()
    {
        // A menu item that goes nowhere is worse than one that is absent, so readers never see it.
        // An administrator does, with the reason, or the entry has simply vanished for them too and
        // there is nothing to act on.
        var name = nameof(AProviderTheDeploymentStoppedConfiguringIsHiddenAndExplained);
        var (configured, db) = NewStore(name, ("Jenkins", "https://ci.example.test"));
        await configured.SaveAsync(Save(FromDeployment("Builds", "Jenkins")), "admin", Ct);

        var without = new PartnerAppsStore(db, new ConfigurationBuilder().Build(), TestMapper.Instance);

        Assert.Empty(await without.ReadVisibleAsync(Ct));
        var forAdmin = (await without.ReadAsync(Ct)).Single();
        Assert.False(forAdmin.Resolved);
        Assert.Equal("partnerApps.providerNotConfigured", forAdmin.DetailCoded?.Code);
        Assert.Equal("Jenkins", forAdmin.DetailCoded!.Args["provider"]);
        Assert.Equal(forAdmin.DetailCoded.Detail, forAdmin.Detail);
    }

    [Fact]
    public void AvailableProvidersComesFromConfigurationRatherThanAList()
    {
        // Enumerated, so a companion the chart starts supplying appears here with no change on this
        // side, and one it stops supplying disappears instead of lingering as a dead option. A
        // provider configured WITHOUT a public url is not offered: there would be nothing to go to.
        var (store, _) = NewStore(nameof(AvailableProvidersComesFromConfigurationRatherThanAList),
            ("WikiJs", "https://wiki.example.test"),
            ("Gitea", "https://gitea.example.test"),
            ("Mystery", ""));

        Assert.Equal(["Gitea", "WikiJs"], store.AvailableProviders());
    }

    // ------------------------------------------------------------- visibility

    [Fact]
    public async Task DisabledEntriesAreHiddenFromReadersAndKeptForAdministrators()
    {
        // Off hides without deleting, so a temporarily retired app comes back without being
        // retyped - and the administration list has to keep showing it or it would look deleted.
        var (store, _) = NewStore(nameof(DisabledEntriesAreHiddenFromReadersAndKeptForAdministrators));
        await store.SaveAsync(Save(
            Literal("Shown", "https://a.example.test"),
            Literal("Hidden", "https://b.example.test", enabled: false)), "admin", Ct);

        Assert.Equal(["Shown"], (await store.ReadVisibleAsync(Ct)).Select(a => a.Label));
        Assert.Equal(["Shown", "Hidden"], (await store.ReadAsync(Ct)).Select(a => a.Label));
    }

    [Fact]
    public async Task TheMenuKeepsTheOrderItWasSavedIn()
    {
        var (store, _) = NewStore(nameof(TheMenuKeepsTheOrderItWasSavedIn));
        await store.SaveAsync(Save(
            Literal("Third", "https://c.example.test"),
            Literal("First", "https://a.example.test"),
            Literal("Second", "https://b.example.test")), "admin", Ct);

        Assert.Equal(["Third", "First", "Second"], (await store.ReadAsync(Ct)).Select(a => a.Label));
    }

    [Fact]
    public async Task AnUnsetMenuIsEmptyRatherThanAnError()
    {
        var (store, _) = NewStore(nameof(AnUnsetMenuIsEmptyRatherThanAnError));

        Assert.Empty(await store.ReadAsync(Ct));
        Assert.Empty(await store.ReadVisibleAsync(Ct));
    }

    [Fact]
    public async Task AValueEditedIntoNonsenseCostsTheMenuRatherThanThePage()
    {
        // This is one settings row somebody could edit by hand. A parse failure has to lose the
        // waffle, not the application it is drawn in.
        var (store, db) = NewStore(nameof(AValueEditedIntoNonsenseCostsTheMenuRatherThanThePage));
        db.SystemSettings.Add(new SystemSetting
        {
            Key = PartnerAppsStore.SettingKey,
            Value = "{ not json at all",
        });
        await db.SaveChangesAsync(Ct);

        Assert.Empty(await store.ReadAsync(Ct));
    }

    // ------------------------------------------------------------- validation

    [Theory]
    [InlineData("javascript:alert(1)")]
    [InlineData("data:text/html,<script>")]
    [InlineData("/projects")]
    [InlineData("gitea.example.test")]
    [InlineData("ftp://files.example.test")]
    public async Task RefusesAnAddressThatIsNotHttp(string url)
    {
        // An administrator sets these for EVERY user, so the value lands in an href on every page.
        // A relative path is a mistake rather than a shortcut here: a partner app is by definition
        // somewhere else.
        var (store, _) = NewStore(nameof(RefusesAnAddressThatIsNotHttp) + url);

        var error = await store.SaveAsync(Save(Literal("Bad", url)), "admin", Ct);

        Assert.Equal("partnerApps.unsafeAddress", error?.Code);
        Assert.Empty(await store.ReadAsync(Ct));
    }

    [Fact]
    public async Task RefusesAnEntryThatIsBothTypedAndFollowed()
    {
        // Two sources for one address is a question nobody should have to answer at read time.
        var (store, _) = NewStore(nameof(RefusesAnEntryThatIsBothTypedAndFollowed),
            ("Gitea", "https://gitea.example.test"));

        var error = await store.SaveAsync(
            Save(new SavePartnerAppDto { Label = "Both", Url = "https://a.example.test", Provider = "Gitea" }),
            "admin", Ct);

        Assert.Equal("partnerApps.bothTargets", error?.Code);
    }

    [Fact]
    public async Task RefusesAnEntryWithNowhereToGo()
    {
        var (store, _) = NewStore(nameof(RefusesAnEntryWithNowhereToGo));

        var error = await store.SaveAsync(Save(new SavePartnerAppDto { Label = "Empty" }), "admin", Ct);

        Assert.Equal("partnerApps.noTarget", error?.Code);
        Assert.Equal("Empty", error!.Args["label"]);
    }

    [Fact]
    public async Task RefusesAProviderThisDeploymentDoesNotConfigure()
    {
        // Caught at save time, where an administrator can still fix it, rather than silently
        // becoming an entry nobody can see.
        var (store, _) = NewStore(nameof(RefusesAProviderThisDeploymentDoesNotConfigure),
            ("Gitea", "https://gitea.example.test"));

        var error = await store.SaveAsync(Save(FromDeployment("Builds", "Jenkins")), "admin", Ct);

        Assert.Equal("partnerApps.providerNotConfigured", error?.Code);
        Assert.Equal("Jenkins", error!.Args["provider"]);
    }

    [Fact]
    public async Task DropsBlankRowsButKeepsTheRest()
    {
        // A half-filled row at the end of the editor is a list being written, not a mistake.
        var (store, _) = NewStore(nameof(DropsBlankRowsButKeepsTheRest));

        var error = await store.SaveAsync(Save(
            Literal("Real", "https://a.example.test"),
            new SavePartnerAppDto { Label = "   " }), "admin", Ct);

        Assert.Null(error);
        Assert.Equal(["Real"], (await store.ReadAsync(Ct)).Select(a => a.Label));
    }

    [Fact]
    public async Task RefusesANameTooLongForAMenu()
    {
        var (store, _) = NewStore(nameof(RefusesANameTooLongForAMenu));

        var error = await store.SaveAsync(
            Save(Literal(new string('x', 61), "https://a.example.test")), "admin", Ct);

        Assert.Equal("partnerApps.nameTooLong", error?.Code);
    }

    [Fact]
    public async Task SavingReplacesTheWholeMenu()
    {
        // It is one settings value and the order is the order of the array, so a save states the
        // resulting menu outright rather than amending it.
        var (store, _) = NewStore(nameof(SavingReplacesTheWholeMenu));
        await store.SaveAsync(Save(
            Literal("Old one", "https://a.example.test"),
            Literal("Old two", "https://b.example.test")), "admin", Ct);

        await store.SaveAsync(Save(Literal("Only", "https://c.example.test")), "admin", Ct);

        Assert.Equal(["Only"], (await store.ReadAsync(Ct)).Select(a => a.Label));
    }

    [Fact]
    public async Task RecordsWhoLastChangedTheMenu()
    {
        var (store, db) = NewStore(nameof(RecordsWhoLastChangedTheMenu));

        await store.SaveAsync(Save(Literal("App", "https://a.example.test")), "joe", Ct);

        var setting = db.SystemSettings.Single(s => s.Key == PartnerAppsStore.SettingKey);
        Assert.Equal("joe", setting.UpdatedByName);
    }
}
