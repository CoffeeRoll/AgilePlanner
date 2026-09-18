using AgilePlanner.ApiService.Services;
using AgilePlanner.PluginSdk;
using System.Collections.Generic;
using System.Text.Json;

namespace AgilePlanner.Tests;

/// <summary>
/// What a plugin is allowed to write onto a card.
/// </summary>
/// <remarks>
/// This path had no coverage at all: the card editor renders contributed fields, posts them back,
/// and CardService merges them into Card.PluginState, but no plugin in either repository
/// implements ICardFieldContributor yet, so none of it had ever run. The first time it does will
/// be inside somebody's plugin.
///
/// Two properties are worth pinning. Plugins share one JSON column, so a write by one must not
/// disturb another. And the column is reachable from a request body, so it must accept only keys
/// a contributor actually declared.
/// </remarks>
public class PluginStateWriterTests
{
    /// <summary>
    /// A contributor of the kind a plugin would register, declaring two fields.
    /// </summary>
    private sealed class FakeTriageContributor : ICardFieldContributor
    {
        public string Key => "triage";
        public string DisplayName => "Triage";
        public IReadOnlyList<CardFieldDefinition> Fields =>
        [
            new() { Key = "severity", Label = "Severity", Type = "select",
                    Options = ["Critical", "High", "Medium", "Low"] },
            new() { Key = "notes", Label = "Notes" },
        ];
    }

    private static string Json(JsonDocument doc) => doc.RootElement.GetRawText();

    private static string? Read(JsonDocument doc, string plugin, string field) =>
        doc.RootElement.TryGetProperty(plugin, out var section)
        && section.TryGetProperty(field, out var value)
            ? value.GetString()
            : null;

    [Fact]
    public void WritesValuesUnderThePluginsOwnKey()
    {
        var state = PluginStateWriter.Merge(null, "triage", new Dictionary<string, object?>
        {
            ["severity"] = "High",
        });

        Assert.Equal("High", Read(state, "triage", "severity"));
    }

    [Fact]
    public void OnePluginsWriteLeavesAnotherPluginsSectionAlone()
    {
        // The reason every plugin gets a namespace instead of writing at the root. All plugins
        // share this one column, so a merge that replaced the document would silently destroy
        // data belonging to a plugin the author has never heard of.
        var first = PluginStateWriter.Merge(null, "triage", new Dictionary<string, object?>
        {
            ["severity"] = "High",
        });

        var second = PluginStateWriter.Merge(first, "otherplugin", new Dictionary<string, object?>
        {
            ["rating"] = "5",
        });

        Assert.Equal("High", Read(second, "triage", "severity"));
        Assert.Equal("5", Read(second, "otherplugin", "rating"));
    }

    [Fact]
    public void WritingOneFieldKeepsTheOthersInTheSameSection()
    {
        var state = PluginStateWriter.Merge(null, "triage", new Dictionary<string, object?>
        {
            ["severity"] = "High",
            ["notes"] = "needs a repro",
        });

        state = PluginStateWriter.Merge(state, "triage", new Dictionary<string, object?>
        {
            ["severity"] = "Low",
        });

        Assert.Equal("Low", Read(state, "triage", "severity"));
        Assert.Equal("needs a repro", Read(state, "triage", "notes"));
    }

    [Fact]
    public void ANullValueRemovesTheField()
    {
        var state = PluginStateWriter.Merge(null, "triage", new Dictionary<string, object?>
        {
            ["notes"] = "needs a repro",
        });

        state = PluginStateWriter.Merge(state, "triage", new Dictionary<string, object?>
        {
            ["notes"] = null,
        });

        // Removed rather than stored as null, so "cleared in the editor" and "never set" look the
        // same to a plugin reading it back.
        Assert.Null(Read(state, "triage", "notes"));
        Assert.DoesNotContain("needs a repro", Json(state));
    }

    [Fact]
    public void AcceptsOnlyFieldsTheContributorDeclared()
    {
        var contributor = new FakeTriageContributor();

        var accepted = PluginStateWriter.AcceptDeclared(contributor.Fields,
            new Dictionary<string, string?>
            {
                ["severity"] = "High",
                ["isAdmin"] = "true",       // never declared by this contributor
                ["../../etc"] = "nonsense",
            });

        // Without this the column is an unbounded JSON store writable by anyone who can edit a
        // card, since the request body is client-controlled.
        Assert.Equal(["severity"], accepted.Keys);
        Assert.Equal("High", accepted["severity"]);
    }

    [Fact]
    public void BlankValuesBecomeNullAndValuesAreTrimmed()
    {
        var accepted = PluginStateWriter.AcceptDeclared(new FakeTriageContributor().Fields,
            new Dictionary<string, string?>
            {
                ["severity"] = "  High  ",
                ["notes"] = "   ",
            });

        Assert.Equal("High", accepted["severity"]);
        // Null here is what makes Merge delete the entry, so clearing a field in the editor
        // actually clears it rather than storing whitespace.
        Assert.Null(accepted["notes"]);
    }
}
