using System;
using System.Collections.Generic;
using Microsoft.Extensions.Logging;

namespace AgilePlanner.ApiService.LiveNotices;

/// <summary>
/// The bus for one API instance: every notice goes straight to this process's sinks.
/// </summary>
/// <remarks>
/// Enough for the supported configuration of one replica (Specs/Deployments.md, "One node, one
/// replica"), where every reader is connected to the process that made the change. A deployment
/// with several replicas needs a bus that reaches the others (Specs/SSE.md, "Several replicas").
/// </remarks>
public sealed class InProcessLiveNoticeBus(IEnumerable<ILiveNoticeSink> _sinks, ILogger<InProcessLiveNoticeBus> _logger) : ILiveNoticeBus
{
    public void Publish(long projectId, IReadOnlyCollection<LiveNotice> notices)
    {
        if (notices.Count == 0)
        {
            return;
        }
        foreach (var sink in _sinks)
        {
            try
            {
                sink.Deliver(projectId, notices);
            }
            catch (Exception ex)
            {
                // One transport failing is no reason to keep the notice from the others, or to
                // fail the request whose change it describes.
                _logger.LogWarning(ex, "Live notice sink {Sink} failed for project {ProjectId}", sink.GetType().Name, projectId);
            }
        }
    }
}
