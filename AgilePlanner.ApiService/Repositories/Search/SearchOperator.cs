namespace AgilePlanner.ApiService.Repositories.Search
{
    /// <summary>
    /// How a <see cref="FieldCondition"/> compares a field with its values.
    /// </summary>
    public enum SearchOperator
    {
        /// <summary>
        /// Equal to one of the values. For a date, within one of the days.
        /// </summary>
        In,

        /// <summary>
        /// Contains one of the values, ignoring case. Text fields only.
        /// </summary>
        Contains,

        GreaterThan,
        GreaterOrEqual,
        LessThan,
        LessOrEqual,

        /// <summary>
        /// From the first value to the second, both included.
        /// </summary>
        Between,

        /// <summary>
        /// Not empty. Takes no values.
        /// </summary>
        Has,
    }
}
