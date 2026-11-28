using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using AgilePlanner.PluginSdk;

namespace AgilePlanner.ApiService.Services;

/// <summary>
/// The verdict on a proposed parent: the parent it may have, the reason it may not, or that the
/// card named is not there.
/// </summary>
/// <param name="Parent">The parent card, when the card may sit under it.</param>
/// <param name="Refusal">Why it may not, when it may not.</param>
/// <param name="Gone">The card named does not exist, or is archived.</param>
public readonly record struct ParentCheck(Card? Parent, ApiError? Refusal, bool Gone)
{
    public static readonly ParentCheck None = new(null, null, false);

    public static readonly ParentCheck NotThere = new(null, null, true);
}
