using AgilePlanner.ApiService.Resources;
using AgilePlanner.DataAccess.PlannerContext.Data;
using AgilePlanner.PluginSdk;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace AgilePlanner.Tests;

/// <summary>
/// How a plugin setting resolves, and what happens to secrets (Specs/FrontendPlugins.md).
/// </summary>
public class PluginSettingsTests
{
    private const string Plugin = "Gitea";
    private static readonly CancellationToken Ct = CancellationToken.None;

    private static readonly PluginSettingsSchema Schema = new()
    {
        Fields =
        [
            new("baseUrl", "Base URL", PluginSettingKind.Url, PluginSettingScope.System,
                ConfigurationKey: "ResourceProviders:Gitea:BaseUrl"),
            new("password", "Password", PluginSettingKind.Secret, PluginSettingScope.System),
            new("timeout", "Timeout", PluginSettingKind.Number, PluginSettingScope.System,
                Default: "30"),
            new("defaultOrg", "Default organisation", PluginSettingKind.Text, PluginSettingScope.Project),
        ],
    };

    private static PluginSettingsStore NewStore(
        ApplicationDbContext db, Dictionary<string, string?>? configuration = null)
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(configuration ?? [])
            .Build();

        var protection = new ServiceCollection()
            .AddDataProtection().SetApplicationName("AgilePlanner").Services
            .BuildServiceProvider()
            .GetRequiredService<IDataProtectionProvider>();

        return new PluginSettingsStore(db, config, protection, NullLogger<PluginSettingsStore>.Instance);
    }

    private static async Task<PluginSettingsStore.ResolvedSetting> ResolveOne(
        PluginSettingsStore store, string key, long? projectId = null)
    {
        var resolved = await store.ResolveAsync(Plugin, Schema, projectId, Ct);
        return resolved.First(r => r.Field.Key == key);
    }

    [Fact]
    public async Task FallsBackToDeploymentConfigurationSoExistingInstallsKeepWorking()
    {
        using var db = InMemoryDb.NewContext(nameof(FallsBackToDeploymentConfigurationSoExistingInstallsKeepWorking));
        var store = NewStore(db, new() { ["ResourceProviders:Gitea:BaseUrl"] = "https://git.example.com" });

        var setting = await ResolveOne(store, "baseUrl");

        // Nothing has to migrate: today's environment variable is still the value until someone
        // overrides it in the UI.
        Assert.Equal("https://git.example.com", setting.Value);
        Assert.Equal(PluginSettingsStore.PluginSettingSource.Configuration, setting.Source);
    }

    [Fact]
    public async Task AStoredValueOverridesDeploymentConfiguration()
    {
        using var db = InMemoryDb.NewContext(nameof(AStoredValueOverridesDeploymentConfiguration));
        var store = NewStore(db, new() { ["ResourceProviders:Gitea:BaseUrl"] = "https://from-env" });

        await store.WriteAsync(Plugin, Schema, null,
            new Dictionary<string, string?> { ["baseUrl"] = "https://from-ui" }, "admin", Ct);

        var setting = await ResolveOne(store, "baseUrl");

        // The other way round would make the UI a lie: an admin would change a value and watch
        // nothing happen.
        Assert.Equal("https://from-ui", setting.Value);
        Assert.Equal(PluginSettingsStore.PluginSettingSource.System, setting.Source);
    }

    [Fact]
    public async Task FallsBackToTheDeclaredDefaultWhenNothingElseSuppliesOne()
    {
        using var db = InMemoryDb.NewContext(nameof(FallsBackToTheDeclaredDefaultWhenNothingElseSuppliesOne));
        var store = NewStore(db);

        Assert.Equal("30", (await ResolveOne(store, "timeout")).Value);
        Assert.Equal(PluginSettingsStore.PluginSettingSource.Default, (await ResolveOne(store, "timeout")).Source);

        // And genuinely unset stays unset rather than becoming an empty string, which a plugin
        // would have to distinguish from "deliberately blank".
        var unset = await ResolveOne(store, "baseUrl");
        Assert.Null(unset.Value);
        Assert.Equal(PluginSettingsStore.PluginSettingSource.Unset, unset.Source);
    }

    [Fact]
    public async Task AProjectValueBeatsTheSystemValue()
    {
        using var db = InMemoryDb.NewContext(nameof(AProjectValueBeatsTheSystemValue));
        var store = NewStore(db);

        await store.WriteAsync(Plugin, Schema, 7,
            new Dictionary<string, string?> { ["defaultOrg"] = "team-seven" }, "admin", Ct);

        Assert.Equal("team-seven", (await ResolveOne(store, "defaultOrg", 7)).Value);
        // And does not leak into another project.
        Assert.Null((await ResolveOne(store, "defaultOrg", 8)).Value);
    }

    [Fact]
    public async Task ResettingReturnsTheSettingToWhatItInherits()
    {
        using var db = InMemoryDb.NewContext(nameof(ResettingReturnsTheSettingToWhatItInherits));
        var store = NewStore(db, new() { ["ResourceProviders:Gitea:BaseUrl"] = "https://from-env" });

        await store.WriteAsync(Plugin, Schema, null,
            new Dictionary<string, string?> { ["baseUrl"] = "https://from-ui" }, "admin", Ct);
        Assert.True(await store.ResetAsync(Plugin, null, "baseUrl", Ct));

        // Back to inheriting, not blank. This is why Reset is a delete rather than a write of "".
        var setting = await ResolveOne(store, "baseUrl");
        Assert.Equal("https://from-env", setting.Value);
        Assert.Equal(PluginSettingsStore.PluginSettingSource.Configuration, setting.Source);
    }

    [Fact]
    public async Task ASecretIsEncryptedAtRestAndReadableThroughTheStore()
    {
        using var db = InMemoryDb.NewContext(nameof(ASecretIsEncryptedAtRestAndReadableThroughTheStore));
        var store = NewStore(db);

        await store.WriteAsync(Plugin, Schema, null,
            new Dictionary<string, string?> { ["password"] = "hunter2" }, "admin", Ct);

        var row = db.PluginSettings.Single(s => s.Key == "password");
        Assert.True(row.IsSecret);
        Assert.DoesNotContain("hunter2", row.Value);

        // The plugin itself still reads the plaintext - that is the point of encrypting at rest
        // rather than hashing.
        Assert.Equal("hunter2", (await ResolveOne(store, "password")).Value);
    }

    [Fact]
    public async Task OmittingAKeyLeavesItAloneRatherThanClearingIt()
    {
        using var db = InMemoryDb.NewContext(nameof(OmittingAKeyLeavesItAloneRatherThanClearingIt));
        var store = NewStore(db);

        await store.WriteAsync(Plugin, Schema, null,
            new Dictionary<string, string?> { ["password"] = "hunter2", ["baseUrl"] = "https://a" },
            "admin", Ct);

        // What a form does when it re-submits without echoing back a secret it was never given.
        // If this cleared the value, editing the base URL would silently destroy the credential.
        await store.WriteAsync(Plugin, Schema, null,
            new Dictionary<string, string?> { ["baseUrl"] = "https://b", ["password"] = null },
            "admin", Ct);

        Assert.Equal("hunter2", (await ResolveOne(store, "password")).Value);
        Assert.Equal("https://b", (await ResolveOne(store, "baseUrl")).Value);
    }

    [Fact]
    public async Task RefusesKeysTheSchemaDoesNotDeclare()
    {
        using var db = InMemoryDb.NewContext(nameof(RefusesKeysTheSchemaDoesNotDeclare));
        var store = NewStore(db);

        var rejected = await store.WriteAsync(Plugin, Schema, null,
            new Dictionary<string, string?> { ["notAThing"] = "x" }, "admin", Ct);

        // Stored, it would be invisible in the UI and unreadable by the plugin - a save that
        // appeared to work and changed nothing.
        Assert.Equal(["notAThing"], rejected);
        Assert.Empty(db.PluginSettings.ToList());
    }

    [Fact]
    public async Task RefusesAKeyWrittenAtTheWrongScope()
    {
        using var db = InMemoryDb.NewContext(nameof(RefusesAKeyWrittenAtTheWrongScope));
        var store = NewStore(db);

        // defaultOrg is project-scope; a system admin writing it would produce a row nothing reads.
        var rejected = await store.WriteAsync(Plugin, Schema, null,
            new Dictionary<string, string?> { ["defaultOrg"] = "x" }, "admin", Ct);
        Assert.Equal(["defaultOrg"], rejected);

        // And the reverse: baseUrl is system-scope and cannot be set per project.
        var alsoRejected = await store.WriteAsync(Plugin, Schema, 7,
            new Dictionary<string, string?> { ["baseUrl"] = "https://x" }, "admin", Ct);
        Assert.Equal(["baseUrl"], alsoRejected);
    }

    [Fact]
    public async Task AnUndecryptableSecretDegradesToUnsetInsteadOfThrowing()
    {
        using var db = InMemoryDb.NewContext(nameof(AnUndecryptableSecretDegradesToUnsetInsteadOfThrowing));
        var store = NewStore(db);
        await store.WriteAsync(Plugin, Schema, null,
            new Dictionary<string, string?> { ["password"] = "hunter2" }, "admin", Ct);

        // What a keyring that did not survive a deployment looks like.
        db.PluginSettings.Single(s => s.Key == "password").Value = "not-valid-ciphertext";
        await db.SaveChangesAsync(Ct);

        // One unreadable credential must degrade that plugin, not take down every settings page
        // and every request that reads any setting.
        var resolved = await store.ResolveAsync(Plugin, Schema, null, Ct);
        Assert.Null(resolved.First(r => r.Field.Key == "password").Value);
        Assert.Equal("30", resolved.First(r => r.Field.Key == "timeout").Value);
    }

    /// <summary>
    /// A project-scoped field does not appear on the SYSTEM screen.
    /// </summary>
    /// <remarks>
    /// It used to. It could not resolve a value there (no project row to read, and SetAsync
    /// refuses to write a system row for a project field), so it rendered as a permanently empty
    /// box that silently rejected anything typed into it. Reported as "a lot of empty fields and
    /// it is not clear what they would contribute", which is exactly right.
    /// </remarks>
    [Fact]
    public async Task ProjectScopedFieldsAreNotOfferedAtSystemLevel()
    {
        using var db = InMemoryDb.NewContext(nameof(ProjectScopedFieldsAreNotOfferedAtSystemLevel));
        var store = NewStore(db);

        var resolved = await store.ResolveAsync(Plugin, Schema, null, Ct);

        Assert.DoesNotContain(resolved, r => r.Field.Key == "defaultOrg");
        Assert.Contains(resolved, r => r.Field.Key == "baseUrl");
    }

    /// <summary>
    /// And the converse: a system-scoped field is not offered on a project screen, where saving it
    /// would be refused for the same reason.
    /// </summary>
    [Fact]
    public async Task SystemScopedFieldsAreNotOfferedAtProjectLevel()
    {
        using var db = InMemoryDb.NewContext(nameof(SystemScopedFieldsAreNotOfferedAtProjectLevel));
        var store = NewStore(db);

        var resolved = await store.ResolveAsync(Plugin, Schema, projectId: 7, ct: Ct);

        Assert.Contains(resolved, r => r.Field.Key == "defaultOrg");
        Assert.DoesNotContain(resolved, r => r.Field.Key == "baseUrl");
    }
}
