namespace AgilePlanner.ApiService.Services;

/// <summary>
/// What planning a container does to one piece of the work under it.
/// </summary>
public enum PlanOutcome
{
    /// <summary>
    /// Open, in the backlog or a sprint that has not started: it moves.
    /// </summary>
    Moves,

    /// <summary>
    /// Open, in the running sprint: it stays, and is listed.
    /// </summary>
    StaysInRunningSprint,

    /// <summary>
    /// Closed: it stays where it was done.
    /// </summary>
    Closed,

    /// <summary>
    /// Already where it is being planned.
    /// </summary>
    AlreadyThere,
}
