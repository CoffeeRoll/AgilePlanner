namespace AgilePlanner.ApiService.Services;

/// <summary>
/// A card's place in the order somebody dragged its project into, kept as a number with room
/// around it.
/// </summary>
/// <remarks>
/// A project's cards share one order, and every list is a part of it: a board cell, a backlog, an
/// epic's children. Ranks are handed out <see cref="Gap"/> apart, so a card dropped between two
/// others takes a number between theirs and nothing else is written. Halving the room each time,
/// that works sixteen times in the same spot before the two neighbours are adjacent, at which
/// point the project is given fresh ranks once and the room is back.
///
/// The rank is the card's <c>SortOrder</c>, which is sent to the browser as a number. With this
/// gap a project would need more than a hundred thousand million cards before a rank outgrew
/// what JavaScript holds exactly.
/// </remarks>
internal static class CardRank
{
    /// <summary>
    /// The room left between neighbours when ranks are handed out fresh.
    /// </summary>
    public const long Gap = 65_536;

    /// <summary>
    /// The rank of the card at a position, counted from zero, when a whole project is ranked
    /// afresh.
    /// </summary>
    public static long At(int position) => (position + 1L) * Gap;

    /// <summary>
    /// The rank that follows the last one, or the first rank when there is none.
    /// </summary>
    public static long After(long? last) => (last ?? 0) + Gap;

    /// <summary>
    /// A rank strictly between two neighbours, or null when they leave no room. A missing
    /// neighbour means the card goes first or last, a gap away from the one that is there.
    /// </summary>
    public static long? Between(long? before, long? after)
    {
        if (before is not long low)
        {
            return after is long first ? first - Gap : Gap;
        }
        if (after is not long high)
        {
            return low + Gap;
        }
        var room = high - low;
        return room >= 2 ? low + (room / 2) : null;
    }
}
