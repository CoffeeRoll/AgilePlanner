using AgilePlanner.PluginSdk;

namespace AgilePlanner.ApiService.Errors;

/// <summary>
/// What a workflow state is refused for.
/// </summary>
public static class WorkflowErrors
{
    public static ApiError StateNameRequired() => new(
        "workflows.stateNameRequired",
        "State name is required.");

    public static ApiError BuiltInStateName(string newName, string closedName) => new(
        "workflows.builtInStateName",
        $"\"{newName}\" and \"{closedName}\" are built-in and always part of every workflow.",
        ("newName", newName),
        ("closedName", closedName));

    public static ApiError StateExists(string name) => new(
        "workflows.stateExists",
        $"State \"{name}\" already exists in this workflow.",
        ("name", name));

    public static ApiError StateNotDeletable() => new(
        "workflows.stateNotDeletable",
        "State not found, or it is a built-in state that cannot be deleted.");
}
