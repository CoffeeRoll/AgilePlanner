using AgilePlanner.PluginSdk;

namespace AgilePlanner.ApiService.Errors;

/// <summary>
/// What adding or deleting a link type is refused for.
/// </summary>
public static class LinkTypeErrors
{
    public static ApiError ForwardLabelRequired() => new(
        "linkTypes.forwardLabelRequired",
        "A forward label is required.");

    public static ApiError SymmetricCannotOrder() => new(
        "linkTypes.symmetricCannotOrder",
        "A link type that reads the same both ways has no direction, so it cannot set an order.");

    public static ApiError BuiltIn() => new(
        "linkTypes.builtIn",
        "Built-in link types cannot be deleted.");
}
