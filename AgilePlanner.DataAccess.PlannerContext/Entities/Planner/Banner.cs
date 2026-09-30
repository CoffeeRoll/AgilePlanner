using System;
using System.Collections.Generic;

namespace AgilePlanner.DataAccess.PlannerContext.Entities.Planner;

/// <summary>
/// A notice rendered directly beneath the navigation bar for every signed-in user: planned
/// downtime, what may be stored on this system, a link to somewhere useful.
/// </summary>
/// <remarks>
/// There is deliberately NO CAP on how many banners exist (AP-24). What keeps the strip usable
/// is <see cref="IsActive"/> and the ordering, not a limit that would eventually refuse the one
/// notice somebody urgently needed to publish.
/// </remarks>
public class Banner
{
    public long Id { get; set; }

    /// <summary>
    /// The project this banner belongs to, or null for an instance-wide one.
    /// </summary>
    /// <remarks>
    /// Nullable rather than two tables or a discriminator: everything else about a banner is
    /// identical in both scopes, and splitting them would duplicate the segments, the ordering
    /// and the validation to express one field.
    /// <para>
    /// A project banner is shown only while that project is the one being viewed, so the strip
    /// does not accumulate a notice from every project somebody belongs to. It also has to be
    /// read-gated: without a check, passing any project id would disclose its notices.
    /// </para>
    /// </remarks>
    public long? ProjectId { get; set; }

    public Project? Project { get; set; }

    /// <summary>
    /// The message as an ordered run of segments, each carrying its own colour and optional
    /// link. Stored as one JSON column rather than a child table.
    /// </summary>
    /// <remarks>
    /// STRUCTURED RATHER THAN MARKUP, and that is the security property as much as the design.
    /// The alternative - a string of HTML or a colour syntax - puts a parser and a sanitiser on
    /// the path between an administrator and every user's browser. Here a colour is a colour and
    /// a link is a link, each validated on its own, and there is no document to escape from.
    /// </remarks>
    public List<BannerSegment> Segments { get; set; } = new();

    /// <summary>
    /// Background colour for the whole strip, as #rgb or #rrggbb. Null uses the theme default.
    /// </summary>
    public string? BackgroundColor { get; set; }

    /// <summary>
    /// Off hides the banner without deleting it, which is how a recurring notice (a maintenance
    /// window, a policy reminder) is kept rather than retyped.
    /// </summary>
    public bool IsActive { get; set; } = true;

    /// <summary>
    /// Whether a reader may dismiss this banner for themselves.
    /// </summary>
    /// <remarks>
    /// FALSE BY DEFAULT, deliberately. A reader who hides a banner does not see it again until
    /// it is edited, so a critical notice that arrives dismissible is one somebody can hide from
    /// themselves by reflex. Opting in per banner makes that a decision rather than an accident.
    /// <para>
    /// The dismissal itself is NOT stored here. It lives in the reader's own browser, keyed by
    /// this banner's UpdatedAt, which is what makes an edited banner reappear with nothing
    /// server-side to clear. This flag only says whether hiding is offered at all.
    /// </para>
    /// </remarks>
    public bool IsDismissible { get; set; }

    /// <summary>
    /// Display order within the strip, lowest first; ties broken by id so the order is stable.
    /// </summary>
    public int SortOrder { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    /// <summary>
    /// Display name of the administrator who last saved it, for the admin list.
    /// </summary>
    public string CreatedByName { get; set; } = string.Empty;
}

/// <summary>
/// One run of text within a banner. Owned by <see cref="Banner"/> and stored inside its JSON
/// column, so it has no key of its own.
/// </summary>
public class BannerSegment
{
    public string Text { get; set; } = string.Empty;

    /// <summary>
    /// Text colour as #rgb or #rrggbb. Null inherits the strip's foreground.
    /// </summary>
    public string? Color { get; set; }

    /// <summary>
    /// Makes this segment a link. Absolute http(s), or a path within the app beginning "/".
    /// </summary>
    public string? Href { get; set; }

    public bool Bold { get; set; }
}
