using System;

namespace AgilePlanner.DataAccess.PlannerContext.Entities.Account;

/// <summary>
/// One preference belonging to one user, as a key/value pair.
/// </summary>
/// <remarks>
/// Generic storage under a typed API. This table does not know what a locale is; the preferences
/// service validates each key it accepts and the DTO names them, so nothing reaches here that the API
/// did not explicitly allow. That split is what lets the next preference - theme, density, default
/// project - be a service change rather than a migration.
/// <para>
/// Per user rather than in the browser, so signing in on a second device does not start from nothing
/// (Specs/Internationalization.md 5.1). The banner dismissal work wanted the same thing and settled
/// for localStorage only because there was nowhere server-side to put it.
/// </para>
/// </remarks>
public class UserSetting
{
    public long Id { get; set; }

    public Guid UserId { get; set; }

    public User User { get; set; } = null!;

    /// <summary>
    /// One of <see cref="UserSettingKeys"/>.
    /// </summary>
    public string Key { get; set; } = string.Empty;

    public string Value { get; set; } = string.Empty;

    public DateTime UpdatedAt { get; set; }
}
