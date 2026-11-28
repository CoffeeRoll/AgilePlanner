using AgilePlanner.ApiService.Resources;
using AgilePlanner.PluginSdk;

namespace AgilePlanner.ApiService.LiveNotices;

/// <summary>
/// Mints per-plugin notifiers. Registered once by the host; the SDK's
/// <c>AddLiveNotices&lt;TPlugin&gt;</c> resolves it and binds the plugin's identity.
/// </summary>
public sealed class LiveNoticesFactory(LiveNoticeBuffer _notices, PluginGate _gate) : ILiveNoticesFactory
{
    public ILiveNotices For(PluginIdentity identity) => new PluginLiveNotices(identity, _notices, _gate);
}
