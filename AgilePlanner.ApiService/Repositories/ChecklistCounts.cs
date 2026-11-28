namespace AgilePlanner.ApiService.Repositories;

/// <summary>
/// How much of a card's checklist is done, out of how many items.
/// </summary>
public readonly record struct ChecklistCounts(int Done, int Total);
