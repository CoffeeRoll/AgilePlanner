using AgilePlanner.ApiService.Resources;
using AgilePlanner.PluginSdk;
using System.Text.Json;

namespace AgilePlanner.Tests;

/// <summary>
/// The capability manifest and the pieces of grant resolution that don't need a database
/// (Specs/PluginDataAccess.md section C): the fingerprint that forces re-approval when a plugin changes
/// what it asks for, and the project-settings blob that must fail CLOSED when it is unreadable.
/// </summary>
public class PluginCapabilityManifestTests
{
    [Fact]
    public void Fingerprint_is_stable_across_ordering_and_duplication()
    {
        // Approval is recorded against this value, so cosmetic churn in a plugin's declaration must
        // not spuriously revoke a grant an admin already made.
        var a = new PluginCapabilityManifest
        {
            Required = [PluginCapabilities.WorkItemsWrite, PluginCapabilities.WorkItemsRead],
        };
        var b = new PluginCapabilityManifest
        {
            Required = [PluginCapabilities.WorkItemsRead],
            Optional = [PluginCapabilities.WorkItemsWrite, PluginCapabilities.WorkItemsRead],
        };

        Assert.Equal(a.Fingerprint(), b.Fingerprint());
    }

    [Fact]
    public void Fingerprint_changes_when_a_capability_is_added()
    {
        // The point of the mechanism: an upgrade that starts asking for more cannot inherit
        // yesterday's consent.
        var before = new PluginCapabilityManifest { Required = [PluginCapabilities.WorkItemsRead] };
        var after = new PluginCapabilityManifest
        {
            Required = [PluginCapabilities.WorkItemsRead, PluginCapabilities.WorkItemsDelete],
        };

        Assert.NotEqual(before.Fingerprint(), after.Fingerprint());
    }

    [Fact]
    public void Fingerprint_changes_when_the_plugin_starts_asking_to_act_without_a_user()
    {
        // Same capabilities, but now unattended - the riskiest change a manifest can make, so it
        // must not slip through as "no change".
        var before = new PluginCapabilityManifest { Required = [PluginCapabilities.WorkItemsWrite] };
        var after = new PluginCapabilityManifest
        {
            Required = [PluginCapabilities.WorkItemsWrite],
            RequiresSystemActor = true,
        };

        Assert.NotEqual(before.Fingerprint(), after.Fingerprint());
    }

    [Fact]
    public void All_deduplicates_and_orders_deterministically()
    {
        var manifest = new PluginCapabilityManifest
        {
            Required = [PluginCapabilities.WorkItemsWrite],
            Optional = [PluginCapabilities.WorkItemsWrite, PluginCapabilities.WorkItemsRead],
        };

        Assert.Equal([PluginCapabilities.WorkItemsRead, PluginCapabilities.WorkItemsWrite], manifest.All);
    }

    // ---- project settings blob ----

    [Fact]
    public void Project_settings_default_to_denied_when_absent()
    {
        Assert.False(PluginGrantStore.ReadProjectSettings(null, "Any").SystemActorAllowed);
        Assert.Empty(PluginGrantStore.ReadProjectSettings(null, "Any").Withheld);

        var empty = JsonDocument.Parse("{}");
        Assert.False(PluginGrantStore.ReadProjectSettings(empty, "Any").SystemActorAllowed);
    }

    [Fact]
    public void Project_settings_round_trip_the_opt_in_and_withheld_list()
    {
        var config = JsonDocument.Parse("""
            {"plugins":{"Auto triage":{"withheld":["workitems:delete"],"systemActor":true}}}
            """);

        var settings = PluginGrantStore.ReadProjectSettings(config, "Auto triage");

        Assert.True(settings.SystemActorAllowed);
        Assert.Equal([PluginCapabilities.WorkItemsDelete], settings.Withheld);
    }

    [Fact]
    public void Project_settings_are_per_plugin_and_dont_leak_across_plugins()
    {
        var config = JsonDocument.Parse("""
            {"plugins":{"Auto triage":{"withheld":[],"systemActor":true}}}
            """);

        // Another plugin in the same project gets the default - off.
        Assert.False(PluginGrantStore.ReadProjectSettings(config, "Something else").SystemActorAllowed);
    }

    [Fact]
    public void Malformed_project_settings_fail_closed_rather_than_throwing()
    {
        // A corrupt or hand-edited blob must not grant anything, and must not take the project's
        // settings page down with it.
        var wrongShape = JsonDocument.Parse("""{"plugins":{"Auto triage":"not-an-object"}}""");
        var settings = PluginGrantStore.ReadProjectSettings(wrongShape, "Auto triage");

        Assert.False(settings.SystemActorAllowed);
        Assert.Empty(settings.Withheld);
    }

    // ---- What installing a plugin implies (D3) ----

    [Fact]
    public void Installing_a_plugin_grants_what_it_declared_as_required()
    {
        // Plugins are enabled the moment they load - routes, own schema, in-process code. Denying
        // "may read a card" to something already trusted with that protected nothing and broke
        // working features, so installing IS the consent.
        var manifest = new PluginCapabilityManifest
        {
            Required = [PluginCapabilities.WorkItemsRead, PluginCapabilities.WorkItemsWrite],
        };

        Assert.Equal(
            [PluginCapabilities.WorkItemsRead, PluginCapabilities.WorkItemsWrite],
            manifest.GrantedOnInstall);
    }

    [Fact]
    public void Optional_capabilities_are_not_granted_on_install()
    {
        // Otherwise "optional" means nothing and there is no dial left to turn.
        var manifest = new PluginCapabilityManifest
        {
            Required = [PluginCapabilities.WorkItemsRead],
            Optional = [PluginCapabilities.CommentsWrite],
        };

        Assert.Equal([PluginCapabilities.WorkItemsRead], manifest.GrantedOnInstall);
    }

    [Theory]
    [InlineData(PluginCapabilities.WorkItemsDelete)]
    [InlineData(PluginCapabilities.ProjectsAdmin)]
    public void The_irreversible_capabilities_are_withheld_even_when_required(string capability)
    {
        // The line is recoverability, not how powerful something sounds: a wrong transition can be
        // undone, a deleted work item may not be. A human pause before the irreversible is the one
        // thing a guard against ACCIDENTS actually needs.
        var manifest = new PluginCapabilityManifest
        {
            Required = [PluginCapabilities.WorkItemsRead, capability],
        };

        Assert.Equal([PluginCapabilities.WorkItemsRead], manifest.GrantedOnInstall);
        Assert.True(PluginCapabilities.NeedsExplicitApproval(capability));
    }

    [Theory]
    [InlineData(PluginCapabilities.WorkItemsWrite)]
    [InlineData(PluginCapabilities.WorkItemsTransition)]
    [InlineData(PluginCapabilities.WorkItemsAssign)]
    [InlineData(PluginCapabilities.GraphWrite)]
    public void Ordinary_writes_do_not_need_a_human_first(string capability)
    {
        Assert.False(PluginCapabilities.NeedsExplicitApproval(capability));
    }

    [Fact]
    public void A_plugin_that_declares_nothing_still_gets_nothing()
    {
        Assert.Empty(new PluginCapabilityManifest().GrantedOnInstall);
    }
}
