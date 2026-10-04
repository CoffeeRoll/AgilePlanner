using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace AgilePlanner.PluginSdk;

/// <summary>
/// A user's display identity, as plugins may see it.
/// </summary>
/// <remarks>
/// Presentation only - deliberately NO email, role, or account state. A plugin that
/// legitimately needs emails gets them from the client, which already holds them (the pattern the
/// member-contacts flow uses).
/// </remarks>
public sealed record UserSummary(Guid Id, string DisplayName, string? ProfileImageUrl);

/// <summary>
/// Host-implemented lookup turning user ids a plugin already holds (e.g. the authors of its own
/// rows) into display identity, so plugin UIs can show names and avatars without a core reference.
/// </summary>
public interface IUserDirectory
{
    /// <summary>
    /// Display identity for the given users, keyed by id. Unknown ids are simply absent.
    /// </summary>
    Task<IReadOnlyDictionary<Guid, UserSummary>> GetAsync(
        IReadOnlyCollection<Guid> userIds, CancellationToken ct);
}
