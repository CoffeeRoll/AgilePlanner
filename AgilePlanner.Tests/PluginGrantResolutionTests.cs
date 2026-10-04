using AgilePlanner.ApiService.Resources;
using AgilePlanner.DataAccess.PlannerContext.Data;
using AgilePlanner.DataAccess.PlannerContext.Entities.Account;
using AgilePlanner.PluginSdk;

namespace AgilePlanner.Tests;

/// <summary>
/// What the system tier actually allows a plugin (Specs/PluginDataAccess.md section C, D3).
/// </summary>
/// <remarks>
/// Installing a plugin is the consent event: it is already enabled, serving routes and owning a
/// database schema, so withholding "may read a card" protected nothing. What these pin is the part
/// that still has to hold - an admin's decision is never silently recomputed, the irreversible
/// capabilities always need a yes, and a plugin asking for MORE keeps what it had.
/// </remarks>
public class PluginGrantResolutionTests : IDisposable
{
    private readonly ApplicationDbContext _db = InMemoryDb.NewContext(Guid.NewGuid().ToString());

    public void Dispose() => _db.Dispose();

    private static CancellationToken Ct => CancellationToken.None;

    /// <summary>
    /// PluginCatalog is a process-wide static with no unregister, so every test uses a name
    /// of its own rather than fighting over one.
    /// </summary>
    private static string RegisterPlugin(string suffix, PluginCapabilityManifest manifest)
    {
        var name = $"Test plugin {suffix}";
        // The directory only matters to the frontend asset endpoints, which nothing here touches.
        PluginCatalog.Register(name, typeof(PluginGrantResolutionTests).Assembly, "", manifest);
        return name;
    }

    private PluginGrantStore Store() => new(_db);

    /// <summary>
    /// Writes the grant rows an earlier approval would have left, without going through
    /// SetSystemGrantAsync - which clamps to the CURRENT manifest and so can't express "approved
    /// against an older one".
    /// </summary>
    private async Task RecordApprovalAsync(string plugin, string capabilities, string fingerprint)
    {
        _db.SystemSettings.Add(new SystemSetting
        {
            Key = $"{PluginGate.KeyPrefix}{plugin}{PluginGrantStore.GrantsSuffix}",
            Value = capabilities,
            UpdatedAt = DateTime.UtcNow,
            UpdatedByName = "admin",
        });
        _db.SystemSettings.Add(new SystemSetting
        {
            Key = $"{PluginGate.KeyPrefix}{plugin}{PluginGrantStore.FingerprintSuffix}",
            Value = fingerprint,
            UpdatedAt = DateTime.UtcNow,
            UpdatedByName = "admin",
        });
        await _db.SaveChangesAsync();
    }

    [Fact]
    public async Task An_unreviewed_plugin_holds_what_installing_it_implied()
    {
        var plugin = RegisterPlugin("unreviewed", new PluginCapabilityManifest
        {
            Required = [PluginCapabilities.WorkItemsRead, PluginCapabilities.WorkItemsWrite],
        });

        var approved = await Store().SystemApprovedAsync(plugin, Ct);

        Assert.Equal([PluginCapabilities.WorkItemsRead, PluginCapabilities.WorkItemsWrite], approved);
        Assert.False(await Store().HasBeenReviewedAsync(plugin, Ct));
    }

    [Fact]
    public async Task An_unreviewed_plugin_is_still_refused_the_irreversible_ones()
    {
        var plugin = RegisterPlugin("wants-delete", new PluginCapabilityManifest
        {
            Required = [PluginCapabilities.WorkItemsRead, PluginCapabilities.WorkItemsDelete],
        });

        var approved = await Store().SystemApprovedAsync(plugin, Ct);

        Assert.Contains(PluginCapabilities.WorkItemsRead, approved);
        Assert.DoesNotContain(PluginCapabilities.WorkItemsDelete, approved);
    }

    [Fact]
    public async Task An_admin_can_approve_an_irreversible_capability_explicitly()
    {
        // Withheld by default, not forbidden - the point is that a person decides.
        var plugin = RegisterPlugin("approved-delete", new PluginCapabilityManifest
        {
            Required = [PluginCapabilities.WorkItemsRead, PluginCapabilities.WorkItemsDelete],
        });

        await Store().SetSystemGrantAsync(
            plugin, [PluginCapabilities.WorkItemsRead, PluginCapabilities.WorkItemsDelete], "admin", Ct);

        Assert.Contains(PluginCapabilities.WorkItemsDelete, await Store().SystemApprovedAsync(plugin, Ct));
    }

    [Fact]
    public async Task Revoking_everything_sticks_rather_than_springing_back_on_next_load()
    {
        // The whole reason "never reviewed" is a null fingerprint and not an empty capability list.
        // Getting this wrong would make revocation quietly undo itself.
        var plugin = RegisterPlugin("revoked", new PluginCapabilityManifest
        {
            Required = [PluginCapabilities.WorkItemsRead, PluginCapabilities.WorkItemsWrite],
        });

        await Store().SetSystemGrantAsync(plugin, [], "admin", Ct);

        Assert.Empty(await Store().SystemApprovedAsync(plugin, Ct));
        Assert.True(await Store().HasBeenReviewedAsync(plugin, Ct));
    }

    [Fact]
    public async Task Asking_for_more_denies_the_new_one_and_keeps_the_rest()
    {
        // The behaviour that broke four plugins at once: any manifest change used to zero the whole
        // grant, so a plugin that asked for MORE ended up able to do LESS than before.
        var plugin = RegisterPlugin("grew", new PluginCapabilityManifest
        {
            Required =
            [
                PluginCapabilities.WorkItemsRead,
                PluginCapabilities.WorkItemsWrite,
                PluginCapabilities.WorkItemsTransition, // the new ask
            ],
        });
        await RecordApprovalAsync(
            plugin,
            $"{PluginCapabilities.WorkItemsRead},{PluginCapabilities.WorkItemsWrite}",
            "fingerprint-of-the-older-manifest");

        var approved = await Store().SystemApprovedAsync(plugin, Ct);

        Assert.Contains(PluginCapabilities.WorkItemsRead, approved);
        Assert.Contains(PluginCapabilities.WorkItemsWrite, approved);
        Assert.DoesNotContain(PluginCapabilities.WorkItemsTransition, approved);
    }

    [Fact]
    public async Task A_capability_the_plugin_no_longer_asks_for_is_dropped()
    {
        // Grants are a ceiling on what the CURRENT manifest declares - a stale row must not keep
        // authorizing something the plugin stopped needing.
        var plugin = RegisterPlugin("shrank", new PluginCapabilityManifest
        {
            Required = [PluginCapabilities.WorkItemsRead],
        });
        await RecordApprovalAsync(
            plugin,
            $"{PluginCapabilities.WorkItemsRead},{PluginCapabilities.WorkItemsWrite}",
            "fingerprint-of-the-older-manifest");

        Assert.Equal([PluginCapabilities.WorkItemsRead], await Store().SystemApprovedAsync(plugin, Ct));
    }

    [Fact]
    public async Task A_plugin_that_declares_no_manifest_gets_nothing()
    {
        PluginCatalog.Register("Manifestless plugin", typeof(PluginGrantResolutionTests).Assembly, null!);

        Assert.Empty(await Store().SystemApprovedAsync("Manifestless plugin", Ct));
    }

    [Fact]
    public async Task An_unknown_plugin_gets_nothing()
    {
        Assert.Empty(await Store().SystemApprovedAsync("Never loaded", Ct));
    }
}
