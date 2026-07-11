using AgilePlanner.PluginSdk;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Resources.Providers;

/// <summary>
/// Catch-all provider: any http(s) URL becomes a "link" resource. Runs last, so specialized
/// providers (Gitea, Wiki.js, plugins) get first claim on URLs they recognize.
/// </summary>
public class WebLinkResourceProvider : IResourceProvider
{
    public const string ProviderKey = "link";

    public string Key => ProviderKey;
    public string DisplayName => "Web link";
    public int Priority => 1000;
    public IReadOnlyList<string> Kinds => ["link"];
    public string InputHint => "Any http(s) URL";

    public bool CanResolve(string input) =>
        Uri.TryCreate(input, UriKind.Absolute, out var uri) &&
        (uri.Scheme == "http" || uri.Scheme == "https");

    public Task<ResourceDescriptor?> ResolveAsync(string input, long projectId, CancellationToken ct)
    {
        if (!Uri.TryCreate(input, UriKind.Absolute, out var uri))
        {
            return Task.FromResult<ResourceDescriptor?>(null);
        }

        // Title = host + a trimmed path, e.g. "example.com/docs/spec".
        var path = uri.AbsolutePath.Trim('/');
        var title = path.Length > 0 ? $"{uri.Host}/{(path.Length > 60 ? path[..60] + "…" : path)}" : uri.Host;

        return Task.FromResult<ResourceDescriptor?>(new ResourceDescriptor
        {
            Provider = ProviderKey,
            Kind = "link",
            Uri = uri.ToString(),
            Title = title,
            Url = uri.ToString(),
            ExternalId = null,
            Status = null,
            Synced = true, // nothing more to fetch for a plain link
        });
    }

    public Task<ResourceDescriptor?> RefreshAsync(ResourceRefSnapshot current, CancellationToken ct) =>
        Task.FromResult<ResourceDescriptor?>(null);
}
