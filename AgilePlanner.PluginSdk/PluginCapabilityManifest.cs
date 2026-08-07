using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace AgilePlanner.PluginSdk;

/// <summary>
/// What a plugin says it needs from core data, so an administrator can see it and decide.
/// Declaring a capability never grants it (Specs/PluginDataAccess.md §C).
/// </summary>
public sealed class PluginCapabilityManifest
{
    /// <summary>Capabilities the plugin cannot function without. A plugin whose required set is
    /// not fully granted should expect every data call to be refused.</summary>
    public IReadOnlyList<string> Required { get; init; } = [];

    /// <summary>Capabilities the plugin uses when available and degrades gracefully without.</summary>
    public IReadOnlyList<string> Optional { get; init; } = [];

    /// <summary>
    /// Whether the plugin needs to act with no user present (background work). Declaring this does
    /// NOT grant it: system-actor mode is off by default and is opted into per project by that
    /// project's admin. A plugin that declares it must still load and work — with its background
    /// behaviour dormant — in projects that have not opted in.
    /// </summary>
    public bool RequiresSystemActor { get; init; }

    /// <summary>One line an admin reads when approving: why the plugin needs these.</summary>
    public string? Rationale { get; init; }

    /// <summary>Everything requested, required or optional.</summary>
    public IReadOnlyList<string> All =>
        Required.Concat(Optional).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(c => c, StringComparer.Ordinal).ToList();

    /// <summary>
    /// Stable fingerprint of what was requested. Approval is recorded against this, so a plugin
    /// upgrade that starts asking for more cannot silently inherit yesterday's consent — the new
    /// capabilities stay ungranted until an admin approves again.
    /// </summary>
    public string Fingerprint()
    {
        var payload = string.Join("|", All) + $"|systemActor={RequiresSystemActor}";
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(payload));
        return Convert.ToHexString(hash, 0, 8).ToLower(CultureInfo.InvariantCulture);
    }
}

/// <summary>
/// Optional plugin capability: declare what core data access is needed. Without this a plugin gets
/// no data access at all — which is the correct default for the many plugins that never touch core
/// records.
/// </summary>
public interface IPluginCapabilityDeclaration
{
    PluginCapabilityManifest Capabilities { get; }
}
