using System;

namespace AgilePlanner.ApiService.Resources;

/// <summary>
/// Normalizing incoming dates to UTC before they reach the database.
/// </summary>
/// <remarks>
/// Postgres <c>timestamptz</c> requires a UTC kind and throws on anything else, so every date that
/// arrives from a client has to pass through here on its way to an entity.
/// <para>
/// This was a private static in <c>CardService</c>, <c>SprintService</c> and
/// <c>TaskImportService</c> (Specs/CodeQualityReview.md C5). The three were not identical -
/// <c>SprintService</c> called <see cref="DateTime.SpecifyKind"/> unconditionally while the others
/// short-circuited on an already-UTC value - although they did agree on every input.
/// </para>
/// </remarks>
public static class Timestamps
{
    /// <summary>
    /// The same instant, expressed as UTC.
    /// </summary>
    /// <remarks>
    /// The <see cref="DateTimeKind.Local"/> case is the reason this is worth a method and a test
    /// rather than a one-liner. All three original copies relabelled a local time as UTC instead
    /// of converting it, which moves the instant by the server's offset: a client sending
    /// <c>10:00+02:00</c> means 08:00 UTC, but <c>SpecifyKind</c> on the parsed local value stores
    /// whatever the wall clock said. `System.Text.Json` produces exactly that kind for any date
    /// carrying a non-zero offset, so this was reachable from the API, not theoretical.
    /// <para>
    /// <see cref="DateTimeKind.Unspecified"/> is deliberately relabelled rather than converted.
    /// Those are date-only values ("2026-01-01"), where the user meant the calendar day and there
    /// is no offset to honour; converting would shift them across a day boundary.
    /// </para>
    /// </remarks>
    public static DateTime? ToUtc(DateTime? value) => value?.Kind switch
    {
        null => null,
        DateTimeKind.Utc => value,
        DateTimeKind.Local => value.Value.ToUniversalTime(),
        _ => DateTime.SpecifyKind(value.Value, DateTimeKind.Utc),
    };
}
