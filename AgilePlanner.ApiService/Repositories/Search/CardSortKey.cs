namespace AgilePlanner.ApiService.Repositories.Search
{
    /// <summary>
    /// One key of a search's sort order. Empty values sort last whichever way the key runs.
    /// </summary>
    public sealed record CardSortKey(CardSearchField Field, bool Descending);
}
