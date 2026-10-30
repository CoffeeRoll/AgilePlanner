using System;

namespace AgilePlanner.ApiService.Repositories.Search
{
    /// <summary>
    /// A span of time in UTC, from <see cref="From"/> up to but not including <see cref="Until"/>.
    /// </summary>
    /// <remarks>
    /// One day in a search is a range rather than a date, because the two kinds of date a card has
    /// need different boundaries. A due date is a calendar day stored at UTC midnight, so its day
    /// runs midnight to midnight UTC. A creation time is an instant, so "today" for it runs from
    /// midnight to midnight where the person searching is. The search service works out which;
    /// the compiler only compares.
    /// </remarks>
    public readonly record struct DateRange(DateTime From, DateTime Until);
}
