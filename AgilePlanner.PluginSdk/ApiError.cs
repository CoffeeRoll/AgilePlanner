using System.Collections.Generic;
using System.Linq;

namespace AgilePlanner.PluginSdk;

/// <summary>
/// A refusal a user reads: a stable code, the values its message needs, and the English sentence.
/// </summary>
/// <remarks>
/// <para>
/// Every refusal AgilePlanner sends has this shape, and <see cref="PluginControllerBase"/> sends a
/// plugin's the same way: as ProblemDetails, with <c>code</c> and <c>args</c> beside the
/// <c>detail</c>. The web client looks the code up in its catalog and writes the message in the
/// reader's language with the arguments filled in: counts as numbers, calendar days as ISO dates,
/// names as given. When it does not know the code, it shows <see cref="Detail"/> instead, so the
/// detail is always the whole sentence in English.
/// </para>
/// <para>
/// A code is dotted and named by area (<c>banners.segmentTooLong</c>), and is never reused for a
/// different meaning: a client that knows a code knows what it means.
/// </para>
/// <para>
/// The web client's catalog knows AgilePlanner's own codes. Plugins do not ship catalogs yet, so a
/// plugin's refusal reaches the reader as its <see cref="Detail"/>; give it a code under the
/// plugin's own prefix all the same (<c>triage.queueFull</c>), so it keeps its meaning when they do.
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
