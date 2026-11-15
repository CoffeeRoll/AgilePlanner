using AgilePlanner.PluginSdk;
using System;

namespace AgilePlanner.ApiService.Errors;

/// <summary>
/// An <see cref="ApiError"/> thrown where a rule is checked, for code that has no way to return one.
/// </summary>
/// <remarks>
/// <para>
/// A rule checked several calls below the controller cannot hand an error back up through every
/// caller, so it throws this, and <see cref="ApiErrorExceptionFilter"/> answers with the same 400
/// that <c>Invalid(ApiError)</c> gives. The message is the English detail, so a log line still says
/// what happened.
/// </para>
/// <para>
/// Deliberately NOT an <see cref="InvalidOperationException"/>. Controllers still catch those and
/// answer <c>Invalid(ex.Message)</c>, which keeps the sentence and drops the code, so deriving from
/// it would let those blocks swallow a coded error. It also keeps a rule's refusal apart from the
/// framework's own exceptions, which no user should be shown.
/// </para>
/// </remarks>
public sealed class ApiErrorException(ApiError error, int status = 400) : Exception(error.Detail)
{
    public ApiError Error { get; } = error;

    /// <summary>
    /// The HTTP status the refusal is answered with. 400 unless the rule is about something
    /// other than the request itself, such as 409 for a card that changed underneath it.
    /// </summary>
    public int Status { get; } = status;
}
