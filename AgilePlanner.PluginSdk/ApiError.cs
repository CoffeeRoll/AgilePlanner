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
/// A plugin's code is its package id, a colon, and a name: <c>AgilePlanner.Plugins.Triage:queueFull</c>.
/// The web client reads it from the plugin's own catalog (<c>locales/&lt;locale&gt;.json</c> in its
/// package, under <c>errors.queueFull</c>), and shows <see cref="Detail"/> when the catalog does
/// not have it.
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
