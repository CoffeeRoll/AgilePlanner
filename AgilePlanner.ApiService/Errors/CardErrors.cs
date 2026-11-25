using AgilePlanner.PluginSdk;
using System;
using System.Globalization;

namespace AgilePlanner.ApiService.Errors;

/// <summary>
/// What a card is refused for: program planning, sprints, and the subtask hierarchy.
/// </summary>
public static class CardErrors
{
    public static ApiError ProgramTypesOnly() => new(
        "cards.programTypesOnly",
        "Programs only plan Program Epics and Milestones.");

    public static ApiError ProgramEpicOutsideProgram() => new(
        "cards.programEpicOutsideProgram",
        "Program Epics can only be created inside a program.");

    public static ApiError ParentProgramEpicElsewhere(string program) => new(
        "cards.parentProgramEpicElsewhere",
        $"The parent Program Epic must belong to the parent program \"{program}\".",
        ("program", program));

    /// <summary>
    /// Outside the parent Program Epic's range, either end of which may be open (null).
    /// </summary>
    public static ApiError OutsideProgramEpicDates(DateTime? start, DateTime? due) => new(
        "cards.outsideProgramEpicDates",
        $"Dates must fall within the parent Program Epic's range ({Day(start) ?? "open"} - {Day(due) ?? "open"}).",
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

    public static ApiError OwnParent() => new(
        "cards.ownParent",
        "A card can't be its own parent.");

    public static ApiError ParentInAnotherProject() => new(
        "cards.parentInAnotherProject",
        "The parent must be a card in the same project.");

    public static ApiError CannotParent(string child, string parent) => new(
        "cards.cannotParent",
        $"A {child} can't be a subtask of a {parent}.",
        ("child", child),
        ("parent", parent));

    public static ApiError OnlyEpicsJoinProgramEpics() => new(
        "cards.onlyEpicsJoinProgramEpics",
        "Only epics can be assigned to a Program Epic.");

    public static ApiError ProgramEpicOutsideParentProgram() => new(
        "cards.programEpicOutsideParentProgram",
        "The Program Epic must belong to the project's parent program.");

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
