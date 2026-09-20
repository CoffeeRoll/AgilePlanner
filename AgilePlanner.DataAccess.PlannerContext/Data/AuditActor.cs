using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;

namespace AgilePlanner.DataAccess.PlannerContext.Data;

/// <summary>
/// Who is responsible for the changes about to be saved. Set on the <see cref="ApplicationDbContext"/>
/// for the life of a request (or a plugin call), and stamped onto every <see cref="AuditEntry"/>
/// the save produces.
/// </summary>
/// <param name="UserId">The acting person's name, or "system" when nobody is present.</param>
/// <param name="Source">One of <see cref="AuditSource"/>.</param>
/// <param name="PluginName">The plugin carrying out the change, when one is.</param>
public sealed record AuditActor(string UserId, string Source, string? PluginName = null)
{
    /// <summary>
    /// The app acting on its own: migrations, seeding, background maintenance. Also the
    /// safe default, so an un-attributed write is recorded as system rather than blamed on
    /// whoever happened to be last.
    /// </summary>
    public static readonly AuditActor System = new("system", AuditSource.System);

    /// <summary>
    /// A person acting through the app.
    /// </summary>
    public static AuditActor User(string userName) => new(userName, AuditSource.User);

    /// <summary>
    /// A plugin acting on a person's behalf - both are recorded, because both are true.
    /// </summary>
    public static AuditActor PluginForUser(string pluginName, string userName)
        => new(userName, AuditSource.Plugin, pluginName);

    /// <summary>
    /// A plugin acting on its own authority, with no user (see the system-actor opt-in).
    /// </summary>
    public static AuditActor PluginAlone(string pluginName)
        => new("system", AuditSource.Plugin, pluginName);
}
