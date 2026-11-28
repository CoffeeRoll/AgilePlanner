using System.Collections.Generic;

namespace AgilePlanner.ApiService.LiveNotices;

/// <summary>
/// Carries notices from where a change is made to every place a reader may be connected
/// (Specs/SSE.md, "Where notices travel").
/// </summary>
/// <remarks>
/// The seam between the API instances. With one replica, the only implementation is
/// <see cref="InProcessLiveNoticeBus"/>, which hands notices straight to this process's sinks. With
/// several, an implementation over a broker (PostgreSQL LISTEN/NOTIFY, RabbitMQ) sends each notice
/// to every instance, and each instance hands it to its own sinks. Nothing that raises a notice
/// changes either way.
/// </remarks>
public interface ILiveNoticeBus
{
    /// <summary>
    /// Sends these notices to every reader connected to the project, wherever they are connected.
    /// Never throws: a notice that cannot be sent is a page that reloads later, not a failed
    /// request.
    /// </summary>
    void Publish(long projectId, IReadOnlyCollection<LiveNotice> notices);
}
