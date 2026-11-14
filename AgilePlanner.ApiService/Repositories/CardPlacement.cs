namespace AgilePlanner.ApiService.Repositories;

/// <summary>
/// Where a card sits: the board, column, lane and sprint it names, each of which it may not.
/// </summary>
public readonly record struct CardPlacement(long? BoardId, long? ColumnId, long? SwimlaneId, long? SprintId);
