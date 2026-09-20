namespace AgilePlanner.ApiService.Services;

/// <summary>
/// What bounds a task export or import (Specs/ImportExport.md).
/// </summary>
/// <remarks>
/// One constant, used by BOTH ends on purpose. A cap that only binds on import is a trap: the
/// product would happily produce files it then refuses, and the person holding one would have no
/// way to tell before trying.
///
/// A count of ITEMS rather than a byte size, because bytes vary with description length and comment
/// volume - a byte cap rejects unpredictably, while a count is something the export screen can show
/// before the download ("318 items") and a person can reason about.
///
/// The number exists to stop a pathological file from filling a database, not to ration normal use,
/// so it is set high enough that nobody meets it by accident: a thousand tasks is one to two
/// megabytes of JSON, and a project that genuinely holds more can still be exported in buckets.
/// </remarks>
public static class TaskTransferLimits
{
    public const int MaxItems = 1000;
}
