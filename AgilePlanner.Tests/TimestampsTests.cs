using AgilePlanner.ApiService.Resources;

namespace AgilePlanner.Tests;

/// <summary>
/// Normalizing an incoming date to UTC, which every date from a client passes through.
/// </summary>
/// <remarks>
/// This existed three times as a private static in <c>CardService</c>, <c>SprintService</c> and
/// <c>TaskImportService</c> (Specs/CodeQualityReview.md C5), untested in all three, and all three
/// mishandled one of the four kinds the same way.
///
/// The four cases are worth writing out because they are not interchangeable: two of them must
/// convert the instant, one must relabel it WITHOUT converting, and getting those two backwards
/// silently moves a date by the server's UTC offset - a class of bug nobody reports as a bug,
/// they report it as "the due date is a day early".
/// </remarks>
public class TimestampsTests
{
    [Fact]
    public void Null_stays_null()
        => Assert.Null(Timestamps.ToUtc(null));

    [Fact]
    public void A_utc_value_is_returned_unchanged()
    {
        var utc = new DateTime(2026, 5, 4, 10, 0, 0, DateTimeKind.Utc);

        var result = Timestamps.ToUtc(utc);

        Assert.Equal(utc, result);
        Assert.Equal(DateTimeKind.Utc, result!.Value.Kind);
    }

    /// <summary>
    /// Date-only values ("2026-01-01") arrive Unspecified. The user meant the calendar day and
    /// there is no offset to honour, so the wall clock is kept and only the kind changes.
    /// Converting here would shift a date across a day boundary for anyone east or west of UTC.
    /// </summary>
    [Fact]
    public void An_unspecified_value_is_relabelled_without_moving_the_clock()
    {
        var unspecified = new DateTime(2026, 5, 4, 0, 0, 0, DateTimeKind.Unspecified);

        var result = Timestamps.ToUtc(unspecified);

        Assert.Equal(DateTimeKind.Utc, result!.Value.Kind);
        Assert.Equal(new DateTime(2026, 5, 4, 0, 0, 0), result.Value.Date);
        Assert.Equal(0, result.Value.Hour);
    }

    /// <summary>
    /// The case all three copies got wrong. A local value names a real instant, and relabelling it
    /// as UTC keeps the digits while changing the moment. `System.Text.Json` produces this kind for
    /// any date carrying a non-zero offset, so it is reachable straight from the API.
    /// </summary>
    [Fact]
    public void A_local_value_is_converted_to_the_same_instant_not_relabelled()
    {
        var local = new DateTime(2026, 5, 4, 10, 0, 0, DateTimeKind.Local);

        var result = Timestamps.ToUtc(local);

        Assert.Equal(DateTimeKind.Utc, result!.Value.Kind);
        // The instant is preserved, which is what relabelling would have broken.
        Assert.Equal(local.ToUniversalTime(), result.Value);
    }

    /// <summary>
    /// Stated as a property rather than against a fixed offset, so it holds on a CI agent in any
    /// timezone - including UTC, where the local and relabelled answers coincide and this test
    /// would otherwise pass for the wrong reason.
    /// </summary>
    [Fact]
    public void Converting_a_local_value_never_changes_which_instant_it_names()
    {
        foreach (var hour in new[] { 0, 6, 12, 23 })
        {
            var local = new DateTime(2026, 5, 4, hour, 30, 0, DateTimeKind.Local);

            Assert.Equal(local.ToUniversalTime(), Timestamps.ToUtc(local));
        }
    }

    /// <summary>
    /// Every kind comes back as UTC, because Postgres timestamptz rejects anything else. This is
    /// the property the database actually depends on.
    /// </summary>
    [Fact]
    public void Every_kind_comes_back_as_utc()
    {
        foreach (var kind in new[] { DateTimeKind.Utc, DateTimeKind.Local, DateTimeKind.Unspecified })
        {
            var value = new DateTime(2026, 5, 4, 10, 0, 0, kind);

            Assert.Equal(DateTimeKind.Utc, Timestamps.ToUtc(value)!.Value.Kind);
        }
    }
}
