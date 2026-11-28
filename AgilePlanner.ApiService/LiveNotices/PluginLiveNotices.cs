using System;
using System.Linq;
using AgilePlanner.ApiService.Resources;
using AgilePlanner.PluginSdk;

namespace AgilePlanner.ApiService.LiveNotices;

/// <summary>
/// The host's side of <see cref="ILiveNotices"/>: a plugin's notices, named for the plugin it was
/// minted for.
/// </summary>
/// <remarks>
/// The plugin's name comes from its host-issued <see cref="PluginIdentity"/>, never from the
/// plugin, so a page that filters notices by plugin hears only that plugin's.
/// </remarks>
public sealed class PluginLiveNotices(PluginIdentity _identity, LiveNoticeBuffer _notices, PluginGate _gate) : ILiveNotices
{
    /// <summary>
    /// Longest topic or id accepted: enough for any name or key, and a bound on what one notice
    /// costs every reader of the project.
    /// </summary>
    public const int MaxLength = 64;

    /// <summary>The action a plugin's notice carries: the plugin's own topic says what kind of change.</summary>
    public const string Action = "changed";

    public void Changed(long projectId, string topic, string? id = null)
    {
        if (string.IsNullOrEmpty(topic) || topic.Length > MaxLength ||
            !topic.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_'))
        {
            throw new ArgumentException(
                $"A topic is 1 to {MaxLength} letters, digits, '.', '-' or '_'; \"{topic}\" is not.", nameof(topic));
        }
        if (id is not null && (id.Length == 0 || id.Length > MaxLength))
        {
            throw new ArgumentException($"An id is 1 to {MaxLength} characters, or null.", nameof(id));
        }
        if (!_gate.IsPluginEnabledForProject(_identity.Name, projectId))
        {
            return;
        }

        _notices.Add(projectId, new LiveNotice
        {
            Kind = LiveNoticeKinds.Plugin,
            Plugin = _identity.Name,
            Topic = topic,
            Id = id,
            Action = Action,
        });
    }
}
