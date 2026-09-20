namespace AgilePlanner.PluginSdk;

/// <summary>
/// Who caused the change currently in flight. Injectable by lifecycle hooks and field contributors,
/// which otherwise cannot tell a user's edit from their own plugin's write - and so react to it,
/// write again, and loop.
/// </summary>
/// <remarks>
/// The host sets this for the duration of a plugin's write and restores it afterwards, so outside a
/// plugin operation <see cref="PluginName"/> is null. It reflects the SAME actor the audit trail
/// records (Specs/PluginDataAccess.md section F), which is the point: what a hook sees and what the trail
/// says can't drift apart.
/// <code>
/// if (origin.PluginName == Key) return null; // don't react to our own writes
/// </code>
/// </remarks>
public interface IChangeOrigin
{
    /// <summary>
    /// The plugin behind the change in flight, or null when a person or the system caused it.
    /// </summary>
    string? PluginName { get; }

    /// <summary>
    /// The user the change is attributed to. Present even for plugin writes made
    /// <c>AsUser</c> - the plugin carried it out, but a person is responsible.
    /// </summary>
    string? UserName { get; }
}
