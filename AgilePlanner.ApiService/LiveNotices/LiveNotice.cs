namespace AgilePlanner.ApiService.LiveNotices;

/// <summary>
/// One thing that changed in a project, as the pages open on that project are told of it.
/// </summary>
/// <remarks>
/// It names the thing and says nothing of what it became (Specs/SSE.md, rule 1). A page that
/// hears of it reloads through the endpoint it already reads, where access is checked as for any
/// other read, so nothing reaches a reader through a notice that the reader could not read anyway.
/// </remarks>
public sealed record LiveNotice
{
    /// <summary>
    /// One of <see cref="LiveNoticeKinds"/>.
    /// </summary>
    public required string Kind { get; init; }

    /// <summary>
    /// The changed thing's id, as text so a plugin's ids need not be numbers. Null when several
    /// things of the kind changed at once, as in an import.
    /// </summary>
    public string? Id { get; init; }

    /// <summary>
    /// What happened: "created", "updated", "deleted", or a transition such as "started".
    /// </summary>
    public required string Action { get; init; }

    /// <summary>
    /// For a plugin's notice, the plugin's key. Set by the host, never by the plugin.
    /// </summary>
    public string? Plugin { get; init; }

    /// <summary>
    /// For a plugin's notice, what of the plugin's changed ("session", "run").
    /// </summary>
    public string? Topic { get; init; }

    /// <summary>
    /// The browser tab whose request caused the change, from its <c>X-Client-Id</c> header, so
    /// that tab can ignore a change it already shows.
    /// </summary>
    public string? Origin { get; init; }
}
