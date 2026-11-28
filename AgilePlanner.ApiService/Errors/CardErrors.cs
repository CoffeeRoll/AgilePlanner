using AgilePlanner.PluginSdk;
using System;
using System.Globalization;

namespace AgilePlanner.ApiService.Errors;

/// <summary>
/// What a card is refused for: where its type may be created, sprints, the hierarchy, and the
/// dates a container sets for what it holds.
/// </summary>
public static class CardErrors
{
    /// <summary>
    /// A type whose scope is projects only, created in a program.
    /// </summary>
    public static ApiError TypeNotInPrograms(string type) => new(
        "cards.typeNotInPrograms",
        $"{type} items can't be created in a program.",
        ("type", type));

    /// <summary>
    /// A type whose scope is programs only, created in a project.
    /// </summary>
    public static ApiError TypeOnlyInPrograms(string type) => new(
        "cards.typeOnlyInPrograms",
        $"{type} items can only be created inside a program.",
        ("type", type));

    /// <summary>
    /// Outside the range of a parent whose type holds its children to its dates. Either end of the
    /// range may be open (null).
    /// </summary>
    public static ApiError OutsideParentDates(string parent, DateTime? start, DateTime? due) => new(
        "cards.outsideParentDates",
        $"Dates must fall within the dates of its parent, {parent}: {Day(start) ?? "open"} - {Day(due) ?? "open"}.",
        ("parent", parent),
        ("start", Day(start)),
        ("due", Day(due)));

    /// <param name="refs">The first few stranded items' refs, already joined, ending in ", ..." when there are more.</param>
    public static ApiError WouldStrandChildren(int count, string refs) => new(
        "cards.wouldStrandChildren",
        $"This date range would strand {count} child item(s) outside it: {refs}. Adjust the children first.",
        ("count", count),
        ("refs", refs));

    public static ApiError ChangedSinceLoaded() => new(
        "cards.changedSinceLoaded",
        "This card was changed by somebody else after it was opened here, so saving would undo "
            + "their change. Reopen the card to see it as it is now, then make the change again.");

    public static ApiError NotSprintable(string type) => new(
        "cards.notSprintable",
        $"{type} items can't be added to a sprint.",
        ("type", type));

    /// <summary>
    /// Closing a card whose type requires its checklist done, with items still open.
    /// </summary>
    public static ApiError ChecklistIncomplete(int open, int total) => new(
        "cards.checklistIncomplete",
        $"This card can close once its checklist is done. Open items: {open} of {total}.",
        ("open", open),
        ("total", total));

    /// <summary>
    /// Planning a card into a sprint as a container, when its type is not a plannable one.
    /// </summary>
    public static ApiError NotPlannable(string type) => new(
        "cards.notPlannable",
        $"{type} items can't be planned into a sprint.",
        ("type", type));

    public static ApiError PlanSprintElsewhere() => new(
        "cards.planSprintElsewhere",
        "That sprint is not in this card's project.");

    public static ApiError PlanSprintCompleted(string sprint) => new(
        "cards.planSprintCompleted",
        $"{sprint} is complete, so nothing can be planned into it.",
        ("sprint", sprint));

    public static ApiError OwnParent() => new(
        "cards.ownParent",
        "A card can't be its own parent.");

    public static ApiError ParentInAnotherProject() => new(
        "cards.parentInAnotherProject",
        "The parent must be in this project, or in the program it sits under.");

    /// <summary>
    /// A parent asked for by id that is not there: removed, or archived.
    /// </summary>
    public static ApiError ParentNotFound() => new(
        "cards.parentNotFound",
        "That parent is no longer there.");

    /// <summary>
    /// A pair the hierarchy does not allow: the parent's level is not above the child's, or its
    /// type holds only other types.
    /// </summary>
    public static ApiError CannotParent(string child, string parent) => new(
        "cards.cannotParent",
        $"A {child} can't go under a {parent}.",
        ("child", child),
        ("parent", parent));

    /// <summary>
    /// A calendar day as an ISO date, which is what the web client's <c>day</c> formatter reads.
    /// </summary>
    private static string? Day(DateTime? d) => d?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    public static ApiError OneScope() => new(
        "cards.oneScope",
        "Name one listing: projectId (with search for a typeahead), search alone, assignedToMe, "
            + "sprintId, backlogProjectId or boardId.");

    public static ApiError ScopeRequired() => new(
        "cards.scopeRequired",
        "A scope is required: projectId, boardId, sprintId, backlogProjectId, search, or assignedToMe.");
}
