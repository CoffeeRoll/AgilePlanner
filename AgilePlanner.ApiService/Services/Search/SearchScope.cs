using System;
using System.Collections.Generic;

namespace AgilePlanner.ApiService.Services.Search;

/// <summary>
/// Who is searching, what they may read, and when and where they are: everything a search's
/// keywords (<c>me</c>, <c>today</c>, <c>-7d</c>) and lookups depend on.
/// </summary>
/// <param name="UserId">The person searching, which is what <c>me</c> means. Null when they have no
/// profile yet, in which case <c>me</c> matches nobody.</param>
/// <param name="ProjectIds">The projects the search may read, already checked: every name, ref and
/// result is looked up within these and nowhere else.</param>
/// <param name="TimeZone">Where "today" is.</param>
/// <param name="UtcNow">Now, passed in so that tests can fix it.</param>
public sealed record SearchScope(
    Guid? UserId,
    IReadOnlyCollection<long> ProjectIds,
    TimeZoneInfo TimeZone,
    DateTime UtcNow)
{
    /// <summary>
    /// The fields the search can name: the core fields, and the plugin fields enabled in
    /// <see cref="ProjectIds"/>.
    /// </summary>
    public SearchFieldSet Fields { get; init; } = SearchFieldSet.Core;

    public DateOnly Today => DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(UtcNow, TimeZone));
}
