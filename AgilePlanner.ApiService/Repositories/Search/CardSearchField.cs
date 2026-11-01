namespace AgilePlanner.ApiService.Repositories.Search
{
    /// <summary>
    /// A part of a card that a search can test or sort by.
    /// </summary>
    /// <remarks>
    /// The repository's vocabulary, not the user's: the search syntax's keys (Services/Search,
    /// <c>SearchFields</c>) map onto these, and <see cref="CardSearchCompiler"/> knows what each one
    /// is stored as. Specs/AdvancedSearch.md D4 lists them with their syntax.
    /// </remarks>
    public enum CardSearchField
    {
        /// <summary>
        /// Free text: the title, or a ref's number.
        /// </summary>
        Text,
        Ref,
        Project,
        Type,
        State,
        Assignee,
        Creator,
        Priority,
        Points,
        Estimate,
        Spent,
        Sprint,
        Epic,
        Parent,
        ProgramEpic,
        Tag,
        Start,
        Due,
        Created,
        Updated,
        Completed,
        Title,
        Description,
        BlockedReason,
        Comment,
        Linked,
        Flagged,
        Blocked,

        /// <summary>
        /// A field a plugin declared. Which one, and how its values read, travels beside it as a
        /// <see cref="PluginValueRef"/>.
        /// </summary>
        Plugin,
    }
}
