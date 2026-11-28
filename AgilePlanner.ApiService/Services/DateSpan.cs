using System;

namespace AgilePlanner.ApiService.Services;

/// <summary>
/// A run of calendar days, both ends included.
/// </summary>
public readonly record struct DateSpan(DateTime Start, DateTime Due)
{
    /// <summary>
    /// The span that covers both.
    /// </summary>
    public DateSpan Join(DateSpan other) => new(
        other.Start < Start ? other.Start : Start,
        other.Due > Due ? other.Due : Due);
}
