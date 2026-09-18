using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace AgilePlanner.PluginSdk;

/// <summary>
/// What a plugin says it needs from core data, so an administrator can see it and decide.
/// Declaring a capability never grants it (Specs/PluginDataAccess.md section C).
/// </summary>
public sealed class PluginCapabilityManifest
{
    /// <summary>
    /// Capabilities the plugin cannot function without. A plugin whose required set is
    /// not fully granted should expect every data call to be refused.
    /// </summary>
    public IReadOnlyList<string> Required { get; init; } = [];

    /// <summary>
    /// Capabilities the plugin uses when available and degrades gracefully without.
    /// </summary>
    public IReadOnlyList<string> Optional { get; init; } = [];

    /// <summary>
    /// Whether the plugin needs to act with no user present (background work). Declaring this does
    /// NOT grant it: system-actor mode is off by default and is opted into per project by that
    /// project's admin. A plugin that declares it must still load and work - with its background
    /// behaviour dormant - in projects that have not opted in.
    /// </summary>
    public bool RequiresSystemActor { get; init; }

    /// <summary>
    /// One line an admin reads when approving: why the plugin needs these.
    /// </summary>
    public string? Rationale { get; init; }

    /// <summary>
    /// Everything requested, required or optional.
    /// </summary>
    public IReadOnlyList<string> All =>
        Required.Concat(Optional).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(c => c, StringComparer.Ordinal).ToList();

    /// <summary>
    /// What a plugin gets simply by being installed: its <see cref="Required"/> set, minus anything
    /// in <see cref="PluginCapabilities.RequireExplicitApproval"/>.
    /// </summary>
    /// <remarks>
    /// Plugins are enabled the moment they load - they serve routes, own a database schema, and run
    /// in-process. Withholding "may read a card" from something already trusted with all of that was
    /// protecting nothing while breaking working features, so installation is treated as the consent
    /// event (D3). <see cref="Optional"/> is excluded on purpose: it is what an admin turns ON, which
    /// is the difference between optional and required actually meaning something.
    /// </remarks>
    public IReadOnlyList<string> GrantedOnInstall =>
        [.. Required
            .Where(c => !PluginCapabilities.NeedsExplicitApproval(c))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(c => c, StringComparer.Ordinal)];

    /// <summary>
    /// Stable fingerprint of what was requested, recorded when an admin approves.
    /// </summary>
    /// <remarks>
    /// It marks a manifest as changed since review, so the UI can ask for another look. It is
    /// deliberately NOT what enforces the change: a newly-declared capability is denied because it
    /// is absent from the stored grant, not because a hash differs. Making the hash load-bearing
    /// meant one added capability revoked every other - a plugin asking for more ended up able to do
    /// less than before, which is nobody's idea of failing closed.
    /// </remarks>
    public string Fingerprint()
    {
        var payload = string.Join("|", All) + $"|systemActor={RequiresSystemActor}";
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(payload));
        return Convert.ToHexString(hash, 0, 8).ToLower(CultureInfo.InvariantCulture);
    }
}

/// <summary>
/// Optional plugin capability: declare what core data access is needed. Without this a plugin gets
/// no data access at all - which is the correct default for the many plugins that never touch core
/// records.
/// </summary>
public interface IPluginCapabilityDeclaration
{
    PluginCapabilityManifest Capabilities { get; }
}
