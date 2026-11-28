using AgilePlanner.PluginSdk;

namespace AgilePlanner.ApiService.Errors;

/// <summary>
/// What an import is refused for, and what it had to change to go ahead.
/// </summary>
/// <remarks>
/// <para>
/// The blockers refuse the file outright. The rest arrive as the preview's notices, beside a count
/// of the items each one affected: a type, state, sprint, assignee or link type this project does
/// not have, and references or plugin data the import had to drop.
/// </para>
/// <para>
/// The counts are numbers, so "1 link" and "2 links" are each language's own plural forms rather
/// than one "link(s)" for both.
/// </para>
/// </remarks>
public static class ImportErrors
{
    // ------------------------------------------------------------ blockers

    public static ApiError NewerFormat(int format) => new(
        "import.newerFormat",
        $"This file was written by a newer version of AgilePlanner (format {format}). Upgrade before importing it.",
        ("format", format));

    public static ApiError NoItems() => new(
        "import.noItems",
        "This file contains no items.");

    public static ApiError TooManyItems(int count, int max) => new(
        "import.tooManyItems",
        $"This file holds {count} items, and at most {max} can be imported at once.",
        ("count", count),
        ("max", max));

    public static ApiError Untitled(int count) => new(
        "import.untitled",
        $"{count} item(s) have no title.",
        ("count", count));

    public static ApiError DuplicateRef(string itemRef) => new(
        "import.duplicateRef",
        $"Two or more items share the ref \"{itemRef}\".",
        ("ref", itemRef));

    // --------------------------------------------- what the import changed

    public static ApiError NoType(string fallback) => new(
        "import.noType",
        $"An item carried no type; using \"{fallback}\".",
        ("fallback", fallback));

    public static ApiError TypeMissing(string type, string fallback) => new(
        "import.typeMissing",
        $"Type \"{type}\" is not in this project; using \"{fallback}\".",
        ("type", type),
        ("fallback", fallback));

    public static ApiError StateMissing(string state, string fallback) => new(
        "import.stateMissing",
        $"\"{state}\" is not in this project; using \"{fallback}\".",
        ("state", state),
        ("fallback", fallback));

    public static ApiError StateUnmatched(string state) => new(
        "import.stateUnmatched",
        $"\"{state}\" could not be matched.",
        ("state", state));

    public static ApiError SprintMissing(string sprint) => new(
        "import.sprintMissing",
        $"Sprint \"{sprint}\" does not exist here; importing without a sprint.",
        ("sprint", sprint));

    public static ApiError NotAMember(string email) => new(
        "import.notAMember",
        $"{email} is not a member here; importing unassigned.",
        ("email", email));

    public static ApiError LinkTypeMissing(string type, string fallback) => new(
        "import.linkTypeMissing",
        $"Link type \"{type}\" is not in this deployment; using \"{fallback}\".",
        ("type", type),
        ("fallback", fallback));

    /// <param name="plugin">The plugin's name, followed by its version when the file gives one.</param>
    public static ApiError PluginDataDropped(string plugin) => new(
        "import.pluginDataDropped",
        $"Data for {plugin} was dropped: it is not installed here.",
        ("plugin", plugin));

    public static ApiError LinksDropped(int count) => new(
        "import.linksDropped",
        $"{count} link(s) point outside this file and were dropped.",
        ("count", count));

    public static ApiError ParentsDropped(int count) => new(
        "import.parentsDropped",
        $"{count} parent reference(s) point outside this file and were dropped.",
        ("count", count));

    public static ApiError SubtasksBecameChecklistItems(int count) => new(
        "import.subtasksBecameChecklistItems",
        $"{count} subtask(s) became checklist items on their parent.",
        ("count", count));

    public static ApiError EpicsDropped(int count) => new(
        "import.epicsDropped",
        $"{count} epic reference(s) point outside this file and were dropped.",
        ("count", count));
}
