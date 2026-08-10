using AgilePlanner.ApiService.Repositories.Interfaces;
using AgilePlanner.ApiService.Services.Interfaces;
using AgilePlanner.DataAccess.PlannerContext.Data;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using AgilePlanner.Dtos.Planner;
using AgilePlanner.Dtos.Resources;
using AgilePlanner.PluginSdk;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Resources;

/// <summary>
/// The reference graph, authorized per call. The underlying <see cref="IResourceGraph"/> attaches
/// links with no permission check at all - it was written to trust the calling plugin's controller.
/// This is the seam that stops trusting it.
/// </summary>
internal sealed class GraphData(PluginCallContext _ctx) : IGraphData
{
    public async Task<ResourceRefDto?> ResolveAsync(long projectId, string input, CancellationToken ct)
    {
        await _ctx.AuthorizeAsync(PluginCapabilities.GraphRead, projectId, isWrite: false, ct);
        return await _ctx.Graph.ResolveAsync(projectId, input, ct);
    }

    public async Task<IReadOnlyList<ResourceLinkDto>> GetForSubjectAsync(
        long projectId, string subjectUri, CancellationToken ct)
    {
        await _ctx.AuthorizeAsync(PluginCapabilities.GraphRead, projectId, isWrite: false, ct);
        return await _ctx.Graph.GetForSubjectAsync(projectId, subjectUri, ct);
    }

    public async Task<ResourceRefDto?> RefreshAsync(long refId, CancellationToken ct)
    {
        // A ref id carries no project, so resolve the owner before deciding anything - the same rule
        // as everywhere else: authority follows the record, not the caller's context.
        var projectId = await _ctx.Owners.OfResourceRefAsync(refId);
        if (projectId is null)
        {
            return null;
        }
        await _ctx.AuthorizeAsync(PluginCapabilities.GraphRead, projectId.Value, isWrite: false, ct);
        return await _ctx.Graph.RefreshAsync(refId, ct);
    }

    public async Task<IReadOnlyDictionary<string, ResourceRefDto>> GetRefsByUrlsAsync(
        long projectId, IReadOnlyCollection<string> urls, CancellationToken ct)
    {
        await _ctx.AuthorizeAsync(PluginCapabilities.GraphRead, projectId, isWrite: false, ct);
        return await _ctx.Graph.GetRefsByUrlsAsync(projectId, urls, ct);
    }

    public async Task<ResourceLinkDto?> AttachAsync(
        long projectId, ResourceDescriptor subject, AttachResourceDto input, CancellationToken ct)
    {
        await _ctx.AuthorizeAsync(PluginCapabilities.GraphWrite, projectId, isWrite: true, ct);
        return await _ctx.WriteAsync(() => _ctx.Graph.AttachAsync(projectId, subject, input, _ctx.AuthorName, ct));
    }

    public async Task<ResourceLinkDto?> AttachAsync(
        long projectId, string subjectInput, AttachResourceDto input, CancellationToken ct)
    {
        await _ctx.AuthorizeAsync(PluginCapabilities.GraphWrite, projectId, isWrite: true, ct);
        return await _ctx.WriteAsync(() => _ctx.Graph.AttachAsync(projectId, subjectInput, input, _ctx.AuthorName, ct));
    }
}
