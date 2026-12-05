using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using System.Text.Json;

namespace AgilePlanner.Tests;

/// <summary>
/// Each seeded card type and level is shown by a translation key the server sends with it. No
/// web source names those keys, so the web client's unused-key check cannot see them; this holds
/// the seed and the en-US catalog to each other instead.
/// </summary>
public class SeedNameKeyTests
{
    private static readonly IReadOnlyDictionary<string, string> Catalog = Load();

    [Fact]
    public void Every_seeded_type_and_level_has_an_english_name()
    {
        var keys = BuiltInCardTypes.Rows.Select(t => t.NameKey)
            .Concat(BuiltInHierarchyLevels.All.Select(l => l.NameKey))
            .Concat(BuiltInHierarchyLevels.All.Select(l => l.PluralNameKey))
            .ToList();

        Assert.All(keys, key => Assert.NotNull(key));
        Assert.DoesNotContain(keys, key => !Catalog.ContainsKey(key!));
    }

    /// <summary>
    /// The key and the stored name say the same thing until someone renames the row, after which
    /// the key is cleared. A seed whose two disagree would show one name here and another there.
    /// </summary>
    [Fact]
    public void Each_seeded_name_is_the_english_its_key_gives()
    {
        Assert.All(BuiltInCardTypes.Rows, t => Assert.Equal(t.Name, Catalog[t.NameKey!]));
        Assert.All(BuiltInHierarchyLevels.All, l => Assert.Equal(l.Name, Catalog[l.NameKey!]));
        Assert.All(BuiltInHierarchyLevels.All, l => Assert.Equal(l.PluralName, Catalog[l.PluralNameKey!]));
    }

    [Fact]
    public void The_catalog_names_no_type_or_level_the_seed_does_not_have()
    {
        var seeded = BuiltInCardTypes.Rows.Select(t => t.NameKey!)
            .Concat(BuiltInHierarchyLevels.All.Select(l => l.NameKey!))
            .Concat(BuiltInHierarchyLevels.All.Select(l => l.PluralNameKey!))
            .ToHashSet();
        string[] prefixes = ["cards.types.", "cards.levels.", "cards.levelPlurals."];

        Assert.DoesNotContain(Catalog.Keys, k =>
            prefixes.Any(p => k.StartsWith(p, StringComparison.Ordinal)) && !seeded.Contains(k));
    }

    private static Dictionary<string, string> Load()
    {
        using var catalog = JsonDocument.Parse(
            File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "en-US.cards.json")));
        var entries = new Dictionary<string, string>();
        Flatten(catalog.RootElement, "cards", entries);
        return entries;
    }

    private static void Flatten(JsonElement node, string prefix, Dictionary<string, string> into)
    {
        foreach (var property in node.EnumerateObject())
        {
            var key = $"{prefix}.{property.Name}";
            if (property.Value.ValueKind == JsonValueKind.Object)
            {
                Flatten(property.Value, key, into);
            }
            else
            {
                into[key] = property.Value.GetString()!;
            }
        }
    }
}
