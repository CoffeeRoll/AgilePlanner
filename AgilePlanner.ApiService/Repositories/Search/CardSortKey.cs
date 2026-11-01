namespace AgilePlanner.ApiService.Repositories.Search
{
    /// <summary>
    /// One key of a search's sort order. Empty values sort last whichever way the key runs.
    /// </summary>
    public sealed record CardSortKey(CardSearchField Field, bool Descending)
    {
        /// <summary>
        /// The plugin field, when <see cref="Field"/> is <see cref="CardSearchField.Plugin"/>.
        /// </summary>
        public PluginValueRef? Plugin { get; init; }
    }
}
