using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace AgilePlanner.ApiService.LiveNotices;

/// <summary>
/// The notices a request raises, held until it has succeeded (Specs/SSE.md, "Where notices come
/// from").
/// </summary>
/// <remarks>
/// <para>
/// Changes raise their notices before they are committed: a card's lifecycle event is raised
/// inside the transaction that saves it. A notice sent then would reach a page that reloads at
/// once and reads the old data, which is worse than no notice, because the page now believes it
/// is up to date. So during a request notices wait here, and <see cref="LiveNoticeMiddleware"/>
/// sends them when the request has answered with success, or drops them when it has not.
/// </para>
/// <para>
/// Outside a request (a background job in its own scope) nothing is held: the notice is sent as
/// it is raised, which is right for a caller that raises it after saving.
/// </para>
/// <para>
/// The same notice raised twice in one request is sent once, so a request that saves a card in
/// two steps does not make every open page reload twice.
/// </para>
/// </remarks>
public sealed class LiveNoticeBuffer(ILiveNoticeBus _bus)
{
    private readonly Lock _lock = new();
    private readonly List<(long ProjectId, LiveNotice Notice)> _held = [];
    private bool _holding;
    private string? _origin;

    /// <summary>
    /// Raises a notice for the pages open on a project.
    /// </summary>
    public void Add(long projectId, LiveNotice notice)
    {
        lock (_lock)
        {
            var stamped = notice with { Origin = _origin };
            if (!_holding)
            {
                _bus.Publish(projectId, [stamped]);
                return;
            }
            if (!_held.Contains((projectId, stamped)))
            {
                _held.Add((projectId, stamped));
            }
        }
    }

    /// <summary>
    /// Starts holding notices, stamped with the tab that sent the request.
    /// </summary>
    internal void Hold(string? origin)
    {
        lock (_lock)
        {
            _holding = true;
            _origin = origin;
        }
    }

    /// <summary>
    /// Sends what was held: the request succeeded, so the changes are committed.
    /// </summary>
    internal void Release()
    {
        List<(long ProjectId, LiveNotice Notice)> held;
        lock (_lock)
        {
            _holding = false;
            held = [.. _held];
            _held.Clear();
        }
        foreach (var project in held.GroupBy(h => h.ProjectId))
        {
            _bus.Publish(project.Key, project.Select(h => h.Notice).ToList());
        }
    }

    /// <summary>
    /// Drops what was held: the request failed, so whatever it changed may not have been kept.
    /// </summary>
    internal void Discard()
    {
        lock (_lock)
        {
            _holding = false;
            _held.Clear();
        }
    }
}
