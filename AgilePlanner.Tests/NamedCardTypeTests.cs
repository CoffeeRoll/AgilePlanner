using System.Text.RegularExpressions;

namespace AgilePlanner.Tests;

/// <summary>
/// No behavior in the API asks which built-in type a card is: it asks the type's level, scope and
/// settings (Specs/CardHierarchy.md, "No types in code"). The seeded rows still name the original
/// eight, in the data project, and that is the only place they are named.
/// </summary>
public partial class NamedCardTypeTests
{
    [GeneratedRegex(@"\bCardType\.(Task|Bug|Story|Epic|Feature|ProgramEpic|Milestone|Subtask)\b")]
    private static partial Regex NamedType();

    /// <summary>
    /// The source tree, found from the test's own folder, so the scan reads what was built.
    /// </summary>
    private static DirectoryInfo Repository()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "AgilePlanner.ApiService")))
        {
            dir = dir.Parent;
        }
        return dir ?? throw new InvalidOperationException("The source tree is not above the test's folder.");
    }

    private static IEnumerable<string> Lines(string project) =>
        Directory.EnumerateFiles(Path.Combine(Repository().FullName, project), "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
            .SelectMany(f => File.ReadAllLines(f).Select((line, i) => $"{Path.GetFileName(f)}:{i + 1}: {line.Trim()}"));

    [Fact]
    public void The_api_names_no_built_in_type()
    {
        var named = Lines("AgilePlanner.ApiService").Where(line => NamedType().IsMatch(line)).ToList();

        Assert.True(named.Count == 0, "Ask the type's level or settings instead:\n" + string.Join("\n", named));
    }

    /// <summary>
    /// A scan that matches nothing passes whatever it reads. The seed names every built-in, so the
    /// pattern is shown to find them there.
    /// </summary>
    [Fact]
    public void The_pattern_finds_the_names_where_the_seed_still_uses_them()
    {
        var seed = Lines("AgilePlanner.DataAccess.PlannerContext").Where(line => line.StartsWith("CardTypeInfo.cs:", StringComparison.Ordinal));

        Assert.Contains(seed, line => NamedType().IsMatch(line));
    }
}
