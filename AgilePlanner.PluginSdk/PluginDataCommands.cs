using AgilePlanner.Dtos.Planner;
using System;
using System.Collections.Generic;

namespace AgilePlanner.PluginSdk;

/// <summary>
/// A field that may or may not be part of an update. Distinguishes "leave this alone" (the default)
/// from "set this to null" - a distinction a plain nullable can't make, and the reason a
/// hand-me-the-whole-DTO update API quietly blanks fields nobody meant to touch.
/// </summary>
/// <example>
/// <code>
/// new UpdateWorkItem { StoryPoints = 5 }          // sets points, leaves everything else
/// new UpdateWorkItem { DueDate = (DateTime?)null } // CLEARS the due date
/// new UpdateWorkItem { Title = "New title" }       // due date untouched
/// </code>
/// </example>
public readonly struct Patch<T>
{
    private readonly T _value;

    private Patch(T value)
    {
        _value = value;
        IsSet = true;
    }

    /// <summary>
    /// False for a field the caller never mentioned.
    /// </summary>
    public bool IsSet { get; }

    /// <summary>
    /// Marks a field as being set, including to null.
    /// </summary>
    /// <remarks>
    /// The implicit conversion below covers the ordinary case. This is what to call when the
    /// intended value IS null, where an implicit conversion cannot tell "set it to null" apart
    /// from "leave it alone".
    /// </remarks>
    public static Patch<T> Set(T value) => new(value);

    /// <summary>
    /// Lets callers write <c>Title = "x"</c> rather than <c>Title = Patch&lt;string&gt;.Set("x")</c>.
    /// </summary>
    public static implicit operator Patch<T>(T value) => Set(value);

    /// <summary>
    /// The new value, or <paramref name="current"/> when this field wasn't part of the update.
    /// </summary>
    public T Or(T current) => IsSet ? _value : current;
}

/// <summary>
/// A new work item. Everything not given follows the project's own defaults.
/// </summary>
public sealed class CreateWorkItem
{
    public required long ProjectId { get; init; }
    public required string Title { get; init; }

    /// <summary>
    /// Work item type id - a built-in enum value (0=Task, 1=Bug, 2=Story, 3=Epic,
    /// 4=Feature) or a custom type's row id. Defaults to Task.
    /// </summary>
    public int TypeId { get; init; }

    public string? Description { get; init; }
    public int? StoryPoints { get; init; }
    public long? Priority { get; init; }
    public IReadOnlyList<string>? Tags { get; init; }
    public long? EpicId { get; init; }
    public long? SprintId { get; init; }
    public DateTime? StartDate { get; init; }
    public DateTime? DueDate { get; init; }
}

/// <summary>
/// Changes to an existing work item. Only the fields you set are touched.
/// </summary>
/// <remarks>
/// Workflow state and assignee are deliberately absent: they have their own capabilities
/// (<see cref="PluginCapabilities.WorkItemsTransition"/>, <see cref="PluginCapabilities.WorkItemsAssign"/>)
/// because they drive process and reassign people's work - granting "may edit a title" should never
/// silently include them.
/// </remarks>
public sealed class UpdateWorkItem
{
    public Patch<string> Title { get; init; }
    public Patch<string?> Description { get; init; }
    public Patch<int?> StoryPoints { get; init; }
    public Patch<long?> Priority { get; init; }
    public Patch<string?> Color { get; init; }

    /// <summary>
    /// Full replacement, as everywhere else in the app - an empty list clears them.
    /// </summary>
    public Patch<IReadOnlyList<string>?> Tags { get; init; }

    public Patch<DateTime?> StartDate { get; init; }
    public Patch<DateTime?> DueDate { get; init; }
    public Patch<long?> EpicId { get; init; }

    /// <summary>
    /// True when nothing was actually set - a no-op the host can skip without a write.
    /// </summary>
    public bool IsEmpty =>
        !Title.IsSet && !Description.IsSet && !StoryPoints.IsSet && !Priority.IsSet && !Color.IsSet
        && !Tags.IsSet && !StartDate.IsSet && !DueDate.IsSet && !EpicId.IsSet;
}

/// <summary>
/// A search across the projects the caller may already see. The scope is set by the host and cannot
/// be widened: <see cref="ProjectIds"/> only ever narrows it (Specs/PluginDataAccess.md section D).
/// </summary>
public sealed class WorkItemQuery
{
    /// <summary>
    /// Restrict to these projects. Any the caller can't reach are dropped, not refused.
    /// Empty or null means "everywhere the caller can see".
    /// </summary>
    public IReadOnlyList<long>? ProjectIds { get; init; }

    /// <summary>
    /// Matches the title, or a ref like "AGP-42".
    /// </summary>
    public string? Term { get; init; }

    public long? TypeId { get; init; }

    /// <summary>
    /// Workflow state name, matched case-insensitively.
    /// </summary>
    public string? State { get; init; }

    public Guid? AssignedUserId { get; init; }
    public string? Tag { get; init; }

    /// <summary>
    /// updated (default) | created | due | priority | title.
    /// </summary>
    public string? Sort { get; init; }

    public bool Descending { get; init; } = true;

    public int Skip { get; init; }

    /// <summary>
    /// Page size. Clamped to <see cref="PluginDataLimits.MaxPageSize"/> - there is no
    /// "give me every card".
    /// </summary>
    public int Take { get; init; } = 50;
}

/// <summary>
/// One page of results, with the pre-paging total so a caller knows to ask for more.
/// </summary>
public sealed class WorkItemPage
{
    public required int Total { get; init; }
    public required IReadOnlyList<CardDto> Items { get; init; }
}

/// <summary>
/// The ceilings that keep a well-meaning loop from rewriting a project unnoticed.
/// </summary>
public static class PluginDataLimits
{
    /// <summary>
    /// Largest page a query will return, however much is asked for.
    /// </summary>
    public const int MaxPageSize = 200;

    /// <summary>
    /// Writes one plugin may make while serving a single request.
    /// </summary>
    public const int MaxWritesPerRequest = 200;

    /// <summary>
    /// Items one batch call may touch.
    /// </summary>
    public const int MaxBatchSize = 100;

    /// <summary>
    /// How deeply plugin writes may nest. A write fires lifecycle hooks; a hook that writes
    /// fires more. Two is enough for legitimate work and turns a cycle into a clean error.
    /// </summary>
    public const int MaxWriteDepth = 2;
}

/// <summary>
/// Thrown when an operation is refused for being too much, rather than not allowed: too many writes
/// in one request, a batch that's too large, or writes nesting into a loop. Separate from
/// <see cref="PluginAccessDeniedException"/> because the answer is different - this one says "slow
/// down", not "you may not".
/// </summary>
public sealed class PluginQuotaExceededException : Exception
{
    public PluginQuotaExceededException(string plugin, string limit, int value)
        : base($"Plugin '{plugin}' exceeded the {limit} limit of {value}.")
    {
        Plugin = plugin;
        Limit = limit;
        Value = value;
    }

    public string Plugin { get; }

    /// <summary>
    /// Which ceiling was hit ("writes per request", "batch size", "write nesting depth").
    /// </summary>
    public string Limit { get; }

    public int Value { get; }
}
