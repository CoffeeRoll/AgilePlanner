using AgilePlanner.PluginSdk;

namespace AgilePlanner.ApiService.Errors;

/// <summary>
/// What a change to a card's checklist is refused for.
/// </summary>
public static class ChecklistErrors
{
    public static ApiError TitleRequired() => new(
        "checklist.titleRequired",
        "A checklist item needs a title.");

    public static ApiError TitleTooLong(int max) => new(
        "checklist.titleTooLong",
        $"A checklist item's title can be at most {max} characters.",
        ("max", max));

    /// <summary>
    /// A new order that leaves an item out, names one twice, or names one from another card.
    /// </summary>
    public static ApiError OrderMismatch() => new(
        "checklist.orderMismatch",
        "The new order must list every item of this checklist exactly once.");
}
