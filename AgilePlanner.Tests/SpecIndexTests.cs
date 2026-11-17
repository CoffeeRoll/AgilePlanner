using System.Text.RegularExpressions;

namespace AgilePlanner.Tests;

/// <summary>
/// Every spec says once what state it is in, in the words the index defines, and the index agrees.
/// </summary>
/// <remarks>
/// A spec's status line is what a reader checks before trusting the rest. With forty specs, some
/// had gained a second line that contradicted the first ("Implemented", then "DRAFT - no code
/// changes yet"), and the index had fallen behind a spec that shipped. Nothing compares them but
/// this.
///
/// It checks the form, not the truth: a spec that says "Design" after its work landed still
/// passes. That part stays with whoever ships the work.
/// </remarks>
public partial class SpecIndexTests
{
    private const string Index = "README.md";

    private static readonly string Folder = Path.Combine(AppContext.BaseDirectory, "Specs");

    [GeneratedRegex(@"^\| \*\*(\w+)\*\* \|")]
    private static partial Regex StatusDefinition();

    [GeneratedRegex(@"^\| \[(\w+)\]\((\w+)\.md\) \| (\w+) \|")]
    private static partial Regex IndexRow();

    [GeneratedRegex(@"^(> )?\*\*Status:?\*\*")]
    private static partial Regex AnyStatusLine();

    [GeneratedRegex(@"^> \*\*Status:\*\* (\w+)")]
    private static partial Regex StatusLine();

    [Fact]
    public void Every_spec_has_one_status_line_under_its_title()
    {
        var wrong = new List<string>();
        foreach (var (name, lines) in Specs())
        {
            var count = lines.Count(line => AnyStatusLine().IsMatch(line));
            if (count != 1)
            {
                wrong.Add($"{name}: {count} status lines");
            }
            else if (!lines[0].StartsWith("# ") || lines[1].Length != 0 || !StatusLine().IsMatch(lines[2]))
            {
                wrong.Add($"{name}: the status line is not the first thing under the title");
            }
        }

        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
    }

    [Fact]
    public void Every_status_is_one_the_index_defines()
    {
        var defined = DefinedStatuses();
        Assert.NotEmpty(defined);

        var wrong = Specs()
            .Select(spec => (spec.Name, Status: StatusOf(spec.Lines)))
            .Where(spec => spec.Status is not null && !defined.Contains(spec.Status))
            .Select(spec => $"{spec.Name}: \"{spec.Status}\" is not one of {string.Join(", ", defined)}")
            .ToList();

        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
    }

    [Fact]
    public void The_index_lists_every_spec_once_with_the_status_the_spec_gives()
    {
        var rows = File.ReadAllLines(Path.Combine(Folder, Index))
            .Select(line => IndexRow().Match(line))
            .Where(match => match.Success)
            .Select(match => (Name: match.Groups[2].Value, Status: match.Groups[3].Value))
            .ToList();
        var specs = Specs().ToDictionary(spec => spec.Name, spec => StatusOf(spec.Lines));

        var wrong = new List<string>();
        foreach (var name in specs.Keys.Where(name => rows.Count(row => row.Name == name) != 1))
        {
            wrong.Add($"{name}: listed {rows.Count(row => row.Name == name)} times in the index");
        }
        foreach (var row in rows)
        {
            if (!specs.TryGetValue(row.Name, out var status))
            {
                wrong.Add($"{row.Name}: in the index, but there is no such spec");
            }
            else if (status != row.Status)
            {
                wrong.Add($"{row.Name}: the index says {row.Status}, the spec says {status}");
            }
        }

        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
    }

    private static HashSet<string> DefinedStatuses() =>
        File.ReadAllLines(Path.Combine(Folder, Index))
            .Select(line => StatusDefinition().Match(line))
            .Where(match => match.Success)
            .Select(match => match.Groups[1].Value)
            .ToHashSet();

    private static string? StatusOf(string[] lines) =>
        lines.Select(line => StatusLine().Match(line))
            .Where(match => match.Success)
            .Select(match => match.Groups[1].Value)
            .FirstOrDefault();

    private static IEnumerable<(string Name, string[] Lines)> Specs() =>
        Directory.GetFiles(Folder, "*.md")
            .Where(path => Path.GetFileName(path) != Index)
            .Select(path => (Path.GetFileNameWithoutExtension(path), File.ReadAllLines(path)));
}
