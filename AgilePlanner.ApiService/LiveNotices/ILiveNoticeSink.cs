using System.Collections.Generic;

namespace AgilePlanner.ApiService.LiveNotices;

/// <summary>
/// Delivers notices to the readers connected to this process, over one transport
/// (Specs/SSE.md, "Where notices travel").
/// </summary>
/// <remarks>
/// The seam between notices and how they reach a browser. Server-sent events are one sink
/// (<see cref="LiveNoticeHub"/>); another transport, a WebSocket say, would be another, registered
/// beside it, and every notice would reach both. The bus does not know which sinks exist.
/// </remarks>
public interface ILiveNoticeSink
{
    /// <summary>
    /// Delivers these notices to this process's readers on the project. Must not throw, and must
    /// not wait on a reader: a slow one is the sink's to deal with.
    /// </summary>
    void Deliver(long projectId, IReadOnlyCollection<LiveNotice> notices);
}
