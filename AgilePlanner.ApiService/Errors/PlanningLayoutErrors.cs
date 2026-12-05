using AgilePlanner.PluginSdk;

namespace AgilePlanner.ApiService.Errors;

/// <summary>
/// What a planning layout is refused for.
/// </summary>
public static class PlanningLayoutErrors
{
    public static ApiError NameRequired() => new(
        "planningLayouts.nameRequired",
        "A layout needs a name.");

    public static ApiError NameTooLong(int max) => new(
        "planningLayouts.nameTooLong",
        $"A layout's name can be at most {max} characters.",
        ("max", max));

    public static ApiError ColumnCount(int max) => new(
        "planningLayouts.columnCount",
        $"A layout has one to {max} columns.",
        ("max", max));

    public static ApiError UnknownColumn(string kind) => new(
        "planningLayouts.unknownColumn",
        $"\"{kind}\" is not a kind of column.",
        ("kind", kind));

    public static ApiError DuplicateColumn() => new(
        "planningLayouts.duplicateColumn",
        "A layout shows each column once.");

    public static ApiError LevelNotFound() => new(
        "planningLayouts.levelNotFound",
        "A level column needs a level of the card hierarchy above work.");

    public static ApiError TooMany(int max) => new(
        "planningLayouts.tooMany",
        $"There can be at most {max} layouts here. Delete one to make room.",
        ("max", max));
}
