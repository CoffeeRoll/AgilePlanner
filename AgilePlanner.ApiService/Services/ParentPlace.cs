namespace AgilePlanner.ApiService.Services;

/// <summary>
/// Where a proposed parent card is, seen from the card that would go under it.
/// </summary>
public enum ParentPlace
{
    /// <summary>
    /// In the same project.
    /// </summary>
    SameProject,

    /// <summary>
    /// In the program the card's project sits directly under.
    /// </summary>
    ParentProgram,

    /// <summary>
    /// Anywhere else, which is never a parent's place.
    /// </summary>
    Elsewhere,
}
