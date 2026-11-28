using Microsoft.Extensions.DependencyInjection;

namespace AgilePlanner.PluginSdk;

/// <summary>
/// Tells the pages open on a project that something of the plugin's changed, so they reload it
/// instead of polling for it (Specs/SSE.md).
/// </summary>
/// <remarks>
/// <para>
/// A notice names the change and carries nothing else: the page that hears it reloads through the
/// plugin's own endpoint, where the plugin decides what the reader may see. So nothing secret
/// belongs in a topic or an id, and nothing needs to be.
/// </para>
/// <para>
/// A notice raised during a request is sent only once the request has succeeded, so a change that
/// is rolled back tells nobody. One raised outside a request is sent at once. A plugin disabled in
/// the project sends nothing.
/// </para>
/// <para>
/// The host puts the plugin's own name on every notice; a plugin cannot send one as another.
/// </para>
/// </remarks>
public interface ILiveNotices
{
    /// <summary>
    /// Tells pages open on <paramref name="projectId"/> that something changed.
    /// </summary>
    /// <param name="projectId">The project whose pages should hear of it.</param>
    /// <param name="topic">What changed, in the plugin's own terms ("session", "run"). Letters,
    /// digits, '.', '-' and '_', up to 64 characters.</param>
    /// <param name="id">Which one, when it is one thing; null when it is several, or the topic as a
    /// whole. Up to 64 characters.</param>
    /// <exception cref="System.ArgumentException">The topic or id is not one a page can be told.</exception>
    void Changed(long projectId, string topic, string? id = null);
}

/// <summary>
/// The DI-safe handle a plugin injects. Generic on the plugin's own entry-point type, as
/// <see cref="IPluginData{TPlugin}"/> is, so each plugin's notices are bound to its own identity.
/// </summary>
public interface ILiveNotices<TPlugin> : ILiveNotices where TPlugin : IAgilePlannerPlugin
{
}

/// <summary>
/// Host-implemented; mints a notifier bound to one plugin's identity.
/// </summary>
public interface ILiveNoticesFactory
{
    ILiveNotices For(PluginIdentity identity);
}

/// <summary>
/// Registration helper a plugin calls from its <see cref="PluginSetupContext"/>.
/// </summary>
public static class LiveNoticesRegistration
{
    /// <summary>
    /// Registers <see cref="ILiveNotices{TPlugin}"/> bound to this plugin's host-issued identity.
    /// Call from <see cref="IAgilePlannerPluginWithContext.ConfigureServices"/>:
    /// <code>context.Services.AddLiveNotices&lt;MyPlugin&gt;(context.Identity);</code>
    /// </summary>
    public static IServiceCollection AddLiveNotices<TPlugin>(this IServiceCollection services, PluginIdentity identity)
        where TPlugin : IAgilePlannerPlugin
    {
        services.AddScoped<ILiveNotices<TPlugin>>(sp =>
            new LiveNoticesHandle<TPlugin>(sp.GetRequiredService<ILiveNoticesFactory>().For(identity)));
        return services;
    }
}

/// <summary>
/// Type-distinct wrapper so each plugin's notifier is its own DI registration.
/// </summary>
internal sealed class LiveNoticesHandle<TPlugin>(ILiveNotices _inner) : ILiveNotices<TPlugin>
    where TPlugin : IAgilePlannerPlugin
{
    public void Changed(long projectId, string topic, string? id = null) => _inner.Changed(projectId, topic, id);
}
