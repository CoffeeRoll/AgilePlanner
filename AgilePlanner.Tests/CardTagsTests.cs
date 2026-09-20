using AgilePlanner.ApiService.Services;

namespace AgilePlanner.Tests;

/// <summary>
/// Tag normalization applied on every card create/update. Pure logic - no database.
/// </summary>
public class CardTagsTests
{
    [Fact]
    public void Normalize_trims_and_drops_empties()
    {
        var tags = CardTags.Normalize(["  backend ", "", "   ", "ui"]);
        Assert.Equal(new[] { "backend", "ui" }, tags);
    }

    [Fact]
    public void Normalize_dedupes_case_insensitively_keeping_the_first_spelling()
    {
        var tags = CardTags.Normalize(["Backend", "backend", "BACKEND", "ui"]);
        Assert.Equal(new[] { "Backend", "ui" }, tags);
    }

    [Fact]
    public void Normalize_truncates_over_long_tags()
    {
        var longTag = new string('x', CardTags.MaxLength + 10);
        var tags = CardTags.Normalize([longTag]);
        Assert.Equal(CardTags.MaxLength, tags[0].Length);
    }

    [Fact]
    public void Normalize_caps_the_tag_count()
    {
        var many = Enumerable.Range(0, CardTags.MaxTags + 5).Select(i => $"tag{i}");
        Assert.Equal(CardTags.MaxTags, CardTags.Normalize(many).Count);
    }

    [Fact]
    public void Normalize_handles_null_input()
    {
        Assert.Empty(CardTags.Normalize(null));
    }
}
