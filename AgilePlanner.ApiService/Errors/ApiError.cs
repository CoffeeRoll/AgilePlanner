using System.Collections.Generic;
using System.Linq;

namespace AgilePlanner.ApiService.Errors;

/// <summary>
/// A refusal a user reads: a stable code, the values its message needs, and the English sentence.
/// </summary>
/// <remarks>
/// The web client looks the code up in its catalog, as <c>errors.&lt;code&gt;</c>, and writes the
/// message in the reader's language with <see cref="Args"/> filled in: counts as numbers, calendar
/// days as ISO dates, names as given. <see cref="Detail"/> stays the English sentence the API has
/// always sent, for logs, curl, plugins, and a client older than the code, which shows it instead
/// (Specs/Internationalization.md 8.3). The specifics travel either way, so nothing an
/// administrator reads gets vaguer.
/// <para>
/// A code is dotted and named by area, like the catalog's keys (<c>banners.segmentTooLong</c>), and
/// is never reused for a different meaning. Each area declares its codes in one class of factories,
/// such as <see cref="BannerErrors"/>, which is where ApiErrorTests finds them to check every one
/// against the catalog.
/// </para>
/// </remarks>
public sealed record ApiError(string Code, string Detail, IReadOnlyDictionary<string, object?> Args)
{
    /// <summary>
    /// An error and the values its message names, each written as <c>("count", max)</c>.
    /// </summary>
    public ApiError(string code, string detail, params (string Name, object? Value)[] args)
        : this(code, detail, args.ToDictionary(arg => arg.Name, arg => arg.Value))
    {
    }

    /// <summary>
    /// The ProblemDetails extensions that carry the code, beside the <c>detail</c> every client reads.
    /// </summary>
    public IReadOnlyDictionary<string, object?> Extensions => new Dictionary<string, object?>
    {
        ["code"] = Code,
        ["args"] = Args,
    };
}
