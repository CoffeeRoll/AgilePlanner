using AgilePlanner.ApiService.Controllers;
using AgilePlanner.ApiService.Resources;
using AgilePlanner.DataAccess.PlannerContext.Data;
using AgilePlanner.DataAccess.PlannerContext.Entities.Account;
using AgilePlanner.Dtos.Plugins;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using System.Reflection;
using System.Reflection.Emit;

namespace AgilePlanner.Tests;

/// <summary>
/// The catalogs a plugin ships, and the two endpoints that hand them to the web client
/// (AgilePlanner.Plugins/Specs/Internationalization.md 2.1).
/// </summary>
/// <remarks>
/// These endpoints are anonymous, as the bundles are, so the file one serves must be one the plugin
/// shipped and nothing else the API process can read. The locale a caller sends is only ever looked
/// up among the plugin's own files, never joined onto a path.
/// </remarks>
public sealed class PluginTranslationsTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("agp-translations-").FullName;

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    /// <summary>
    /// A plugin of its own: an assembly no other test registers, so its package id is its alone.
    /// </summary>
    private LoadedPlugin Plugin(string name)
    {
        var assembly = AssemblyBuilder.DefineDynamicAssembly(new AssemblyName($"Test.Translated.{name}"), AssemblyBuilderAccess.Run);
        return new LoadedPlugin(name, assembly, _directory);
    }

    private string Catalog(string file, string content = "{\"nav\":{\"title\":\"Pipelines\"}}")
    {
        Directory.CreateDirectory(Path.Combine(_directory, "locales"));
        var path = Path.Combine(_directory, "locales", file);
        File.WriteAllText(path, content);
        return path;
    }

    [Theory]
    [InlineData("en-US")]
    [InlineData("de")]
    [InlineData("zh-Hant-TW")]
    public void A_locale_is_a_language_tag(string value) => Assert.True(PluginTranslationFiles.IsLocale(value));

    [Theory]
    [InlineData("")]
    [InlineData("..")]
    [InlineData("../secrets")]
    [InlineData("en-US.json")]
    [InlineData("en_US")]
    [InlineData("en/US")]
    public void Nothing_else_is(string value) => Assert.False(PluginTranslationFiles.IsLocale(value));

    [Fact]
    public void A_plugin_ships_the_catalogs_its_locales_folder_holds_and_nothing_else()
    {
        var english = Catalog("en-US.json");
        Catalog("notes.txt", "not a catalog");
        Catalog("draft copy.json", "{}");

        var found = PluginTranslationFiles.Find(Plugin(nameof(A_plugin_ships_the_catalogs_its_locales_folder_holds_and_nothing_else)));

        Assert.Equal(english, Assert.Single(found).Value);
        Assert.True(found.ContainsKey("en-us"), "A locale is matched whatever its case.");
    }

    [Fact]
    public void A_plugin_with_no_locales_folder_ships_none() =>
        Assert.Empty(PluginTranslationFiles.Find(Plugin(nameof(A_plugin_with_no_locales_folder_ships_none))));

    /// <summary>
    /// The URL carries the fingerprint, which is what lets a catalog be cached for good.
    /// </summary>
    [Fact]
    public void A_changed_catalog_has_a_new_fingerprint()
    {
        var file = Catalog("en-US.json");
        var before = PluginTranslationFiles.Fingerprint(file);

        File.WriteAllText(file, "{\"nav\":{\"title\":\"Builds\"}}");

        Assert.NotEqual(before, PluginTranslationFiles.Fingerprint(file));
    }

    // ------------------------------------------------------------- endpoints

    private static PluginAssetsController Controller(ApplicationDbContext db) =>
        new(new PluginGate(db), NullLogger<PluginAssetsController>.Instance, TestMapper.Instance)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() },
        };

    private LoadedPlugin Registered(string name)
    {
        var plugin = Plugin(name);
        PluginCatalog.Register(plugin.Name, plugin.Assembly, plugin.Directory);
        return plugin;
    }

    [Fact]
    public void The_list_names_each_plugins_catalogs_by_package()
    {
        var plugin = Registered(nameof(The_list_names_each_plugins_catalogs_by_package));
        var file = Catalog("en-US.json");
        using var db = InMemoryDb.NewContext(nameof(The_list_names_each_plugins_catalogs_by_package));

        var list = Assert.IsType<List<PluginTranslationsDto>>(Controller(db).GetTranslations().Value);

        var entry = Assert.Single(list, e => e.Package == plugin.AssemblyName);
        Assert.Equal(
            $"/api/v1/plugins/{plugin.AssemblyName}/locales/en-US.json?v={PluginTranslationFiles.Fingerprint(file)}",
            entry.Locales["en-US"]);
    }

    [Fact]
    public void A_catalog_is_served_as_the_file_the_plugin_shipped()
    {
        var plugin = Registered(nameof(A_catalog_is_served_as_the_file_the_plugin_shipped));
        var file = Catalog("en-US.json");
        using var db = InMemoryDb.NewContext(nameof(A_catalog_is_served_as_the_file_the_plugin_shipped));

        var served = Assert.IsType<PhysicalFileResult>(Controller(db).GetTranslation(plugin.AssemblyName, "en-US"));

        Assert.Equal(file, served.FileName);
        Assert.Equal("application/json", served.ContentType);
    }

    [Theory]
    [InlineData("fr-FR")]
    [InlineData("../en-US")]
    [InlineData("..")]
    public void A_locale_the_plugin_did_not_ship_is_not_found(string locale)
    {
        var plugin = Registered(nameof(A_locale_the_plugin_did_not_ship_is_not_found) + locale.Length);
        Catalog("en-US.json");
        using var db = InMemoryDb.NewContext(nameof(A_locale_the_plugin_did_not_ship_is_not_found) + locale);

        Assert.IsType<NotFoundResult>(Controller(db).GetTranslation(plugin.AssemblyName, locale));
    }

    /// <summary>
    /// The switch that turns a plugin's pages off turns its words off too.
    /// </summary>
    [Fact]
    public void A_disabled_plugins_catalogs_are_neither_listed_nor_served()
    {
        var plugin = Registered(nameof(A_disabled_plugins_catalogs_are_neither_listed_nor_served));
        Catalog("en-US.json");
        using var db = InMemoryDb.NewContext(nameof(A_disabled_plugins_catalogs_are_neither_listed_nor_served));
        db.SystemSettings.Add(new SystemSetting
        {
            Key = $"{PluginGate.KeyPrefix}{plugin.Name}{PluginGate.KeySuffix}",
            Value = "false",
            UpdatedByName = "admin",
        });
        db.SaveChanges();

        var list = Assert.IsType<List<PluginTranslationsDto>>(Controller(db).GetTranslations().Value);

        Assert.DoesNotContain(list, e => e.Package == plugin.AssemblyName);
        Assert.IsType<NotFoundResult>(Controller(db).GetTranslation(plugin.AssemblyName, "en-US"));
    }
}
