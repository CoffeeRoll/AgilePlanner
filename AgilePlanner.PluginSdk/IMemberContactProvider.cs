using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace AgilePlanner.PluginSdk;

/// <summary>A user's handle on an external communication service, matched by email.</summary>
public sealed class MemberContact
{
    /// <summary>The email the handle was resolved from (as passed to the lookup).</summary>
    public required string Email { get; init; }

    /// <summary>The user's CURRENT handle on the service (e.g. the Mattermost username).</summary>
    public required string Handle { get; init; }

    /// <summary>Browser deep link that opens a conversation with the user, when the provider
    /// can construct one.</summary>
    public string? Url { get; init; }
}

/// <summary>
/// Optional plugin capability: resolve project members to their identities on an external
/// communication service (team chat, forums, …). Powers the contact chips on the project
/// Team page. Lookups are LIVE and the host never persists handles — so when a user renames
/// themselves on the service, the next fetch reflects it.
/// </summary>
public interface IMemberContactProvider
{
    /// <summary>Stable key, conventionally matching the plugin ("mattermost").</summary>
    string Key { get; }

    /// <summary>Human-readable service name for UI labels ("Mattermost").</summary>
    string DisplayName { get; }

    /// <summary>Resolves emails to current handles. Emails with no account on the service are
    /// simply absent from the result; empty when the service is unreachable or unconfigured —
    /// never throw.</summary>
    Task<IReadOnlyList<MemberContact>> GetContactsAsync(IReadOnlyList<string> emails, CancellationToken ct);
}
