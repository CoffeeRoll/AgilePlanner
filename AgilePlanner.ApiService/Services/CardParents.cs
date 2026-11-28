using AgilePlanner.ApiService.Errors;
using AgilePlanner.ApiService.Repositories.Interfaces;
using AgilePlanner.ApiService.Services.Interfaces;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Services;

/// <summary>
/// Checks a proposed parent against the card that would go under it: where the parent is, what
/// its type may hold, and whether it is there at all. Every path that sets
/// <see cref="Card.ParentId"/> asks here, so the rule (<see cref="CardHierarchy"/>) is decided in
/// one place.
/// </summary>
public sealed class CardParents(
    ICardRepository _cards,
    ICardTypeCatalog _types,
    ProjectGraphCache _projectGraph)
{
    /// <summary>
    /// The verdict on putting <paramref name="child"/> under the card <paramref name="parentId"/>.
    /// No parent asked for is always allowed.
    /// </summary>
    public async Task<ParentCheck> CheckAsync(Card child, long? parentId)
    {
        if (parentId is not long id)
        {
            return ParentCheck.None;
        }
        if (id == child.Id && child.Id != 0)
        {
            return new ParentCheck(null, CardErrors.OwnParent(), false);
        }

        var parent = await _cards.GetByIdAsync(id);
        if (parent is null)
        {
            return ParentCheck.NotThere;
        }

        var place = await PlaceAsync(child.ProjectId, parent.ProjectId);
        if (place == ParentPlace.Elsewhere)
        {
            return new ParentCheck(null, CardErrors.ParentInAnotherProject(), false);
        }

        var childType = await _types.ResolveAsync(child.CardTypeId);
        var parentType = await _types.ResolveAsync(parent.CardTypeId);
        return CardHierarchy.CanParent(childType, parentType, place)
            ? new ParentCheck(parent, null, false)
            : new ParentCheck(null, CardErrors.CannotParent(childType.Name, parentType.Name), false);
    }

    /// <summary>
    /// Where a card in <paramref name="parentProjectId"/> is, seen from a card in
    /// <paramref name="childProjectId"/>.
    /// </summary>
    public async Task<ParentPlace> PlaceAsync(long childProjectId, long parentProjectId)
    {
        if (childProjectId == parentProjectId)
        {
            return ParentPlace.SameProject;
        }
        var all = await _projectGraph.GetAsync();
        return all.TryGetValue(childProjectId, out var project)
            && project.ParentProjectId == parentProjectId
            && all.TryGetValue(parentProjectId, out var parent)
            && parent.Type == ProjectType.Program
                ? ParentPlace.ParentProgram
                : ParentPlace.Elsewhere;
    }
}
