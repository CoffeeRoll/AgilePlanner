using System;

namespace AgilePlanner.DataAccess.PlannerContext.Entities.Account;

/// <summary>
/// A plugin catalog a system administrator added from the UI
/// (Specs/PluginInstallation.md).
///
/// <para>
/// Catalogs configured by the deployment (<c>Plugins:Catalogs</c>) are NOT stored here. They are
/// the operator's baseline and cannot be removed from the app - the same shape plugin settings
/// use, where deployment configuration is the floor and stored values sit on top.
/// </para>
///
/// <para>
/// Adding one decides what code this server will offer to run, so it is a system-admin action and
/// it goes through the audit trail like every other write.
/// </para>
/// </summary>
public class PluginCatalogSource
{
    public long Id { get; set; }

    /// <summary>
    /// The catalog document's URL. Unique, so adding the same one twice is idempotent
    /// rather than a duplicate row that lists every plugin twice.
    /// </summary>
    public string Url { get; set; } = string.Empty;

    public DateTime AddedAt { get; set; }
    public string AddedByName { get; set; } = string.Empty;
}
