using AgilePlanner.Dtos.Planner;
using System;
using System.Collections.Generic;
using System.Linq;

namespace AgilePlanner.ApiService.Services.Dependencies;

/// <summary>
/// The rules a link that sets an order is checked against the plan by (Specs/DependencyGraph.md,
/// "Problems"). Pure: it reads the cards, links and sprints it is given and nothing else.
/// </summary>
/// <remarks>
/// For a link from a prerequisite P to the card D that waits on it:
/// <list type="bullet">
/// <item>a link to or from a done card is fine;</item>
/// <item>D not planned: fine, there is no plan to be wrong yet;</item>
/// <item>P not planned: an error, <see cref="NotPlanned"/>;</item>
/// <item>the same sprint: a warning, <see cref="SameSprint"/>;</item>
/// <item>two sprints of one project: P's later in the sprint order is <see cref="OutOfOrder"/>;</item>
/// <item>anything else by dates: P starting after D ends is <see cref="OutOfOrder"/>, P ending
/// after D starts is <see cref="Overlaps"/>, and a side without dates cannot be compared.</item>
/// </list>
/// Open cards that wait on each other through order links are a <see cref="Loop"/>. A link in a
/// loop is reported once, as part of the loop.
/// </remarks>
public static class DependencyChecks
{
    public const string OutOfOrder = "outOfOrder";
    public const string NotPlanned = "notPlanned";
    public const string Loop = "loop";
    public const string SameSprint = "sameSprint";
    public const string Overlaps = "overlaps";

    public const string Error = "error";
    public const string Warning = "warning";

    /// <summary>
    /// When a card happens: the sprint it is in, or its own dates. Null when it is not planned.
    /// </summary>
    private sealed record Slot(long? SprintId, DependencySprintDto? Sprint, DateTime? Start, DateTime? End);

    public static List<DependencyProblemDto> Find(
        IReadOnlyCollection<DependencyCardDto> cards,
        IReadOnlyCollection<CardLinkDto> links,
        IReadOnlyCollection<DependencySprintDto> sprints,
        IReadOnlySet<long> orderTypeIds)
    {
        var cardById = cards.ToDictionary(c => c.Id);
        var sprintById = sprints.ToDictionary(s => s.Id);
        var open = OpenOrderLinks(links, cardById, orderTypeIds);

        var problems = new List<DependencyProblemDto>();
        var inLoop = new HashSet<long>();
        foreach (var (cycle, linkIds) in Loops(open))
        {
            problems.Add(new DependencyProblemDto { Kind = Loop, Severity = Error, CardIds = cycle, LinkIds = linkIds });
            inLoop.UnionWith(linkIds);
        }

        foreach (var link in open.Where(l => !inLoop.Contains(l.Id)))
        {
            var kind = Pair(cardById[link.SourceCardId], cardById[link.TargetCardId], sprintById);
            if (kind is null)
            {
                continue;
            }
            problems.Add(new DependencyProblemDto
            {
                Kind = kind,
                Severity = kind is SameSprint or Overlaps ? Warning : Error,
                LinkIds = [link.Id],
                CardIds = [link.SourceCardId, link.TargetCardId],
            });
        }
        return problems;
    }

    /// <summary>
    /// The most open cards in one line of order links inside a sprint. Zero when no two of its
    /// cards are linked. Links in a loop do not count: a loop has no line through it.
    /// </summary>
    public static int LongestChain(
        long sprintId,
        IReadOnlyCollection<DependencyCardDto> cards,
        IReadOnlyCollection<CardLinkDto> links,
        IReadOnlySet<long> orderTypeIds)
    {
        var cardById = cards.ToDictionary(c => c.Id);
        var open = OpenOrderLinks(links, cardById, orderTypeIds);
        var inLoop = Loops(open).SelectMany(l => l.LinkIds).ToHashSet();
        var edges = open
            .Where(l => !inLoop.Contains(l.Id)
                && cardById[l.SourceCardId].SprintId == sprintId
                && cardById[l.TargetCardId].SprintId == sprintId)
            .ToList();
        if (edges.Count == 0)
        {
            return 0;
        }

        var nodes = edges.SelectMany(e => new[] { e.SourceCardId, e.TargetCardId }).Distinct().ToList();
        var incoming = nodes.ToDictionary(n => n, n => edges.Count(e => e.TargetCardId == n));
        var length = nodes.ToDictionary(n => n, _ => 1);
        var ready = new Queue<long>(nodes.Where(n => incoming[n] == 0));
        while (ready.Count > 0)
        {
            var node = ready.Dequeue();
            foreach (var edge in edges.Where(e => e.SourceCardId == node))
            {
                length[edge.TargetCardId] = Math.Max(length[edge.TargetCardId], length[node] + 1);
                if (--incoming[edge.TargetCardId] == 0)
                {
                    ready.Enqueue(edge.TargetCardId);
                }
            }
        }
        return length.Values.Max();
    }

    /// <summary>
    /// Order links whose two ends are both known and both open.
    /// </summary>
    private static List<CardLinkDto> OpenOrderLinks(
        IReadOnlyCollection<CardLinkDto> links,
        IReadOnlyDictionary<long, DependencyCardDto> cardById,
        IReadOnlySet<long> orderTypeIds)
        => links
            .Where(l => orderTypeIds.Contains(l.LinkTypeId)
                && cardById.TryGetValue(l.SourceCardId, out var source) && !source.IsDone
                && cardById.TryGetValue(l.TargetCardId, out var target) && !target.IsDone)
            .ToList();

    private static string? Pair(
        DependencyCardDto prerequisite,
        DependencyCardDto dependent,
        IReadOnlyDictionary<long, DependencySprintDto> sprintById)
    {
        var d = SlotOf(dependent, sprintById);
        if (d is null)
        {
            return null;
        }
        var p = SlotOf(prerequisite, sprintById);
        if (p is null)
        {
            return NotPlanned;
        }
        if (p.SprintId is long sprintId && sprintId == d.SprintId)
        {
            return SameSprint;
        }
        if (p.Sprint is { } ps && d.Sprint is { } ds && ps.ProjectId == ds.ProjectId)
        {
            return ps.Ordinal > ds.Ordinal ? OutOfOrder : null;
        }
        if (p.Start is not { } pStart || p.End is not { } pEnd || d.Start is not { } dStart || d.End is not { } dEnd)
        {
            return null;
        }
        if (pStart > dEnd)
        {
            return OutOfOrder;
        }
        return pEnd > dStart ? Overlaps : null;
    }

    private static Slot? SlotOf(DependencyCardDto card, IReadOnlyDictionary<long, DependencySprintDto> sprintById)
    {
        if (card.SprintId is long sprintId)
        {
            var sprint = sprintById.GetValueOrDefault(sprintId);
            return new Slot(sprintId, sprint, sprint?.StartDate?.Date, sprint?.EndDate?.Date);
        }
        var start = (card.StartDate ?? card.DueDate)?.Date;
        var end = (card.DueDate ?? card.StartDate)?.Date;
        return start is null ? null : new Slot(null, null, start, end);
    }

    /// <summary>
    /// Every group of cards that wait on each other (a strongly connected component of two or
    /// more), as one cycle through it from its lowest card id, and every link inside the group.
    /// </summary>
    private static List<(List<long> Cycle, List<long> LinkIds)> Loops(IReadOnlyCollection<CardLinkDto> links)
    {
        var next = links
            .GroupBy(l => l.SourceCardId)
            .ToDictionary(g => g.Key, g => g.Select(l => l.TargetCardId).Distinct().ToList());
        var nodes = links.SelectMany(l => new[] { l.SourceCardId, l.TargetCardId }).Distinct().OrderBy(n => n).ToList();

        // Tarjan's algorithm, iterative so a long chain cannot overflow the stack.
        var index = new Dictionary<long, int>();
        var low = new Dictionary<long, int>();
        var onStack = new HashSet<long>();
        var stack = new Stack<long>();
        var groups = new List<List<long>>();
        var counter = 0;
        foreach (var root in nodes)
        {
            if (index.ContainsKey(root))
            {
                continue;
            }
            var work = new Stack<(long Node, int Child)>();
            work.Push((root, 0));
            while (work.Count > 0)
            {
                var (node, child) = work.Pop();
                if (child == 0)
                {
                    index[node] = low[node] = counter++;
                    stack.Push(node);
                    onStack.Add(node);
                }
                var successors = next.GetValueOrDefault(node) ?? [];
                if (child < successors.Count)
                {
                    work.Push((node, child + 1));
                    var successor = successors[child];
                    if (!index.ContainsKey(successor))
                    {
                        work.Push((successor, 0));
                    }
                    else if (onStack.Contains(successor))
                    {
                        low[node] = Math.Min(low[node], index[successor]);
                    }
                    continue;
                }
                if (low[node] == index[node])
                {
                    var group = new List<long>();
                    long member;
                    do
                    {
                        member = stack.Pop();
                        onStack.Remove(member);
                        group.Add(member);
                    } while (member != node);
                    if (group.Count > 1)
                    {
                        groups.Add(group);
                    }
                }
                if (work.Count > 0)
                {
                    var parent = work.Peek().Node;
                    low[parent] = Math.Min(low[parent], low[node]);
                }
            }
        }

        var result = new List<(List<long>, List<long>)>();
        foreach (var group in groups)
        {
            var members = group.ToHashSet();
            var start = group.Min();
            result.Add((CycleFrom(start, members, next), links
                .Where(l => members.Contains(l.SourceCardId) && members.Contains(l.TargetCardId))
                .Select(l => l.Id)
                .OrderBy(id => id)
                .ToList()));
        }
        return result.OrderBy(r => r.Item1[0]).ToList();
    }

    /// <summary>
    /// A shortest way round from a card back to itself, inside its group.
    /// </summary>
    private static List<long> CycleFrom(long start, IReadOnlySet<long> members, IReadOnlyDictionary<long, List<long>> next)
    {
        var cameFrom = new Dictionary<long, long>();
        var queue = new Queue<long>();
        queue.Enqueue(start);
        while (queue.Count > 0)
        {
            var node = queue.Dequeue();
            foreach (var successor in (next.GetValueOrDefault(node) ?? []).Where(members.Contains).OrderBy(s => s))
            {
                if (successor == start)
                {
                    var cycle = new List<long> { node };
                    while (cycle[^1] != start)
                    {
                        cycle.Add(cameFrom[cycle[^1]]);
                    }
                    cycle.Reverse();
                    return cycle;
                }
                if (cameFrom.TryAdd(successor, node))
                {
                    queue.Enqueue(successor);
                }
            }
        }
        return [start];
    }
}
