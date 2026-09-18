using System;
using System.Text.Json;

namespace AgilePlanner.DataAccess.PlannerContext.Entities.Planner;

/// <summary>
/// How a change reached the database.
/// </summary>
public static class AuditSource
{
    /// <summary>
    /// A person acting through the app.
    /// </summary>
    public const string User = "user";

    /// <summary>
    /// A plugin acting on a user's behalf, or on its own - see
    /// <see cref="AuditEntry.PluginName"/> and <see cref="AuditEntry.UserId"/>.
    /// </summary>
    public const string Plugin = "plugin";

    /// <summary>
    /// The app itself with no user: migrations, background maintenance, seeding.
    /// </summary>
    public const string System = "system";
}

/// <summary>
/// What happened to the record.
/// </summary>
public static class AuditAction
{
    public const string Created = "Created";
    public const string Updated = "Updated";

    /// <summary>
    /// Covers both a hard delete and a soft delete (IsDeleted flipped true), because
    /// the distinction is an implementation detail - the record left the user's world either way.
    /// </summary>
    public const string Deleted = "Deleted";
}

/// <summary>
/// One recorded change to one record. Written automatically for EVERY mutation that goes through
/// <c>ApplicationDbContext</c>, whoever caused it, so "who changed this and when" always has an
/// answer - and so a plugin acting on core data is attributable (Specs/PluginDataAccess.md section F).
/// </summary>
public class AuditEntry
{
    public long Id { get; set; }

    /// <summary>
    /// CLR type name of the record ("Card", "Sprint", ...).
    /// </summary>
    public string EntityName { get; set; } = string.Empty;

    /// <summary>
    /// The record's key when it is a single long - 0 for anything else
    /// (see <see cref="EntityKey"/>, which is always populated).
    /// </summary>
    public long EntityId { get; set; }

    /// <summary>
    /// The record's key as text. Handles Guid keys (users) and composite keys, which
    /// <see cref="EntityId"/> cannot represent.
    /// </summary>
    public string? EntityKey { get; set; }

    /// <summary>
    /// One of <see cref="AuditAction"/>.
    /// </summary>
    public string Action { get; set; } = string.Empty;

    /// <summary>
    /// The acting user's name, or "system" when nobody was present. For a plugin acting
    /// on a user's behalf this is still the USER - <see cref="PluginName"/> says which software
    /// carried it out.
    /// </summary>
    public string UserId { get; set; } = string.Empty;

    /// <summary>
    /// One of <see cref="AuditSource"/>.
    /// </summary>
    public string Source { get; set; } = AuditSource.System;

    /// <summary>
    /// The plugin that performed the change, when one did. Null for direct user action.
    /// </summary>
    public string? PluginName { get; set; }

    /// <summary>
    /// The owning project, when the record has one - the practical way to read an audit
    /// trail ("what happened in this project?").
    /// </summary>
    public long? ProjectId { get; set; }

    public DateTime Timestamp { get; set; }

    /// <summary>
    /// The change itself: for updates, only the properties that actually changed, each
    /// with its before and after value; for creates and deletes, the record's values. Sensitive
    /// property values are redacted rather than stored.
    /// </summary>
    public JsonDocument Changes { get; set; } = default!;
}
