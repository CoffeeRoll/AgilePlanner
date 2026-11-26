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

    public static ApiError NotDeleted() => new(
        "cardTypes.notDeleted",
        "That card type could not be deleted.");
}
