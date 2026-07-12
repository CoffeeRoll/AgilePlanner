using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace AgilePlanner.PluginSdk;

/// <summary>A repository as listed by a source-control provider plugin.</summary>
public sealed class RepositoryInfo
{
    /// <summary>Provider-scoped identifier, e.g. "owner/repo".</summary>
    public required string FullName { get; init; }

    public string? DefaultBranch { get; init; }

    /// <summary>Browser URL of the repository.</summary>
    public string? HtmlUrl { get; init; }

    /// <summary>URL a CI agent would clone (http(s) clone URL).</summary>
    public string? CloneUrl { get; init; }
}

/// <summary>The result of creating a branch.</summary>
public sealed class CreatedBranch
{
    public required string Name { get; init; }

    /// <summary>Browser URL of the new branch, when the provider can construct one.</summary>
    public string? Url { get; init; }
}

/// <summary>Outcome of a branch-creation attempt: the branch, or a human-readable reason it
/// failed (conflict, auth, unreachable) — so hosts never have to guess at a generic error.</summary>
public sealed class BranchCreationResult
{
    public CreatedBranch? Branch { get; init; }

    /// <summary>Set when creation failed; suitable to show the user as-is.</summary>
    public string? Error { get; init; }

    public static BranchCreationResult Ok(CreatedBranch branch) => new() { Branch = branch };

    public static BranchCreationResult Fail(string error) => new() { Error = error };
}

/// <summary>
/// Optional plugin capability: source-control hosting. Powers the "create branch from a
/// task" flow and repository pickers. The host fans out to every registered provider
/// (filtered per project through the plugin gate), so UIs stay provider-agnostic.
/// </summary>
public interface IRepositoryProvider
{
    /// <summary>Stable key, conventionally matching the plugin's resource provider ("gitea").</summary>
    string Key { get; }

    string DisplayName { get; }

    /// <summary>Repositories visible to the plugin's configured credentials. Empty when the
    /// backing service is unreachable or unconfigured — never throw.</summary>
    Task<IReadOnlyList<RepositoryInfo>> ListRepositoriesAsync(CancellationToken ct);

    /// <summary>Branch names of one repository; empty on failure.</summary>
    Task<IReadOnlyList<string>> ListBranchesAsync(string repoFullName, CancellationToken ct);

    /// <summary>Creates a branch from an existing one. Never throws — failures come back as
    /// <see cref="BranchCreationResult.Error"/> with a user-presentable reason.</summary>
    Task<BranchCreationResult> CreateBranchAsync(string repoFullName, string newBranch, string fromBranch, CancellationToken ct);
}
