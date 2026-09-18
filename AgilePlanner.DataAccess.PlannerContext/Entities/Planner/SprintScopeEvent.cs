using System;

namespace AgilePlanner.DataAccess.PlannerContext.Entities.Planner;

/// <summary>
/// One scope change on an ACTIVE sprint: a card entered (Added) or left (removed) while the
/// sprint was running - the raw data behind "scope change" on sprint reports. Title and
/// points are SNAPSHOTS taken at the moment of the change, so the log stays truthful even
/// after the card is renamed, re-estimated, or deleted (CardId/SprintId are plain ids on
/// purpose - no FK, so hard-deleting a card can't take its history with it).
/// </summary>
public class SprintScopeEvent
{
    public long Id { get; set; }
    public long SprintId { get; set; }
    public long CardId { get; set; }
    public string CardTitle { get; set; } = string.Empty;
    public int? StoryPoints { get; set; }

    /// <summary>
    /// True when the card entered the sprint; false when it left.
    /// </summary>
    public bool Added { get; set; }

    public DateTime OccurredAt { get; set; }
}
