using AgilePlanner.PluginSdk;

namespace AgilePlanner.ApiService.Errors;

/// <summary>
/// What editing or deleting a project's card type is refused for.
/// </summary>
public static class CardTypeErrors
{
    /// <summary>
    /// Answered as a 404: outside the project's custom types, the type is not there to edit.
    /// </summary>
    public static ApiError NotCustom() => new(
        "cardTypes.notCustom",
        "Not a custom type of this project (built-ins can't be edited).");

    /// <summary>
    /// Answered as a 404: the type to edit as a built-in is not one.
    /// </summary>
    public static ApiError NotBuiltIn() => new(
        "cardTypes.notBuiltIn",
        "Not a built-in type.");

    public static ApiError BuiltIn() => new(
        "cardTypes.builtIn",
        "Built-in types can't be deleted.");

    public static ApiError InUse() => new(
        "cardTypes.inUse",
        "This type is still used by some cards. Reassign them first.");

    public static ApiError UnknownLevel() => new(
        "cardTypes.unknownLevel",
        "There is no such level in the hierarchy.");

    public static ApiError LevelNameRequired() => new(
        "cardTypes.levelNameRequired",
        "A level needs a name.");

    /// <summary>
    /// Adding a level at rank 0, or deleting the work level: work is rank 0, and stays there.
    /// </summary>
    public static ApiError WorkLevelFixed() => new(
        "cardTypes.workLevelFixed",
        "The work level is always rank 0 and can't be moved or deleted.");

    public static ApiError LevelInUse() => new(
        "cardTypes.levelInUse",
        "Some card types sit on this level. Move them to another level first.");

    /// <summary>
    /// A level change that would turn a type with cards from work into a container or a marker, or
    /// back: its cards would leave, or arrive on, every board and sprint.
    /// </summary>
    public static ApiError KindChangeMovesCards() => new(
        "cardTypes.kindChangeMovesCards",
        "Cards of this type would move on or off every board. Change it only while no card has it.");

    /// <summary>
    /// A level change that would put some card's parent level at or below the card's own.
    /// </summary>
    public static ApiError LevelBreaksPairs(int count) => new(
        "cardTypes.levelBreaksPairs",
        $"On that level, {count} card(s) would sit under a parent that can't hold them. Move them first.",
        ("count", count));

    public static ApiError UnknownScope(string scope) => new(
        "cardTypes.unknownScope",
        $"\"{scope}\" is not a scope. Use Project, Program or Both.",
        ("scope", scope));

    public static ApiError UnknownAllowedType() => new(
        "cardTypes.unknownAllowedType",
        "A type in the list of what it may hold does not exist.");

    public static ApiError NotDeleted() => new(
        "cardTypes.notDeleted",
        "That card type could not be deleted.");
}
