using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace AgilePlanner.ApiService.LiveNotices;

/// <summary>
/// Every open stream, and the way notices reach the ones on the project they concern
/// (Specs/SSE.md).
/// </summary>
/// <remarks>
/// <para>
/// In-process, with no backplane, because the API runs as one replica (Specs/Deployments.md, "One
/// node, one replica"): every stream and every change are in this process. A second replica would
/// need one, and that is listed where the one-replica decision is.
/// </para>
/// <para>
/// The streams are kept in one set and scanned per publish. A deployment holds tens of open
/// streams, a few hundred at the very most, which a scan handles in microseconds; an index by
/// project would be more code to keep right for no measurable gain.
/// </para>
/// </remarks>
public sealed class LiveNoticeHub
{
    /// <summary>
    /// Notices held for one reader before the rest are dropped in favor of a resync.
    /// </summary>
    public const int QueueLength = 256;

    /// <summary>
    /// Streams one user may hold open at once: enough for every tab a person keeps, and a ceiling
    /// on a client that opens them in a loop.
    /// </summary>
    public const int StreamsPerUser = 10;

    private readonly Lock _lock = new();
    private readonly HashSet<LiveStream> _streams = [];

    /// <summary>
    /// Opens a stream on a project for a reader whose access has been checked, or returns null
    /// when they already hold <see cref="StreamsPerUser"/>.
    /// </summary>
    public LiveStream? Open(long projectId, Guid userId)
    {
        lock (_lock)
        {
            if (_streams.Count(s => s.UserId == userId) >= StreamsPerUser)
            {
                return null;
            }
            var stream = new LiveStream(this, projectId, userId);
            _streams.Add(stream);
            return stream;
        }
    }

    /// <summary>
    /// Tells every stream open on the project of these changes.
    /// </summary>
    public void Publish(long projectId, IReadOnlyCollection<LiveNotice> notices)
    {
        if (notices.Count == 0)
        {
            return;
        }
        LiveStream[] readers;
        lock (_lock)
        {
            readers = _streams.Where(s => s.ProjectId == projectId).ToArray();
        }
        foreach (var reader in readers)
        {
            foreach (var notice in notices)
            {
                reader.Offer(notice);
            }
        }
    }

    /// <summary>
    /// Ends every stream a user holds, on any project, so each reconnects and has its access
    /// checked again. Used when the user loses a membership: working out which projects that
    /// affects (a program's members reach its children) would repeat the access rules here.
    /// </summary>
    public void CloseUser(Guid userId)
    {
        foreach (var stream in Snapshot(s => s.UserId == userId))
        {
            stream.Close();
        }
    }

    /// <summary>
    /// Ends every stream, when the API is stopping. A held request would otherwise delay the
    /// shutdown until the host gives up on it.
    /// </summary>
    public void CloseAll()
    {
        foreach (var stream in Snapshot(_ => true))
        {
            stream.Close();
        }
    }

    /// <summary>
    /// How many streams are open.
    /// </summary>
    public int Count
    {
        get
        {
            lock (_lock)
            {
                return _streams.Count;
            }
        }
    }

    internal void Remove(LiveStream stream)
    {
        lock (_lock)
        {
            _streams.Remove(stream);
        }
    }

    private LiveStream[] Snapshot(Func<LiveStream, bool> which)
    {
        lock (_lock)
        {
            return _streams.Where(which).ToArray();
        }
    }
}
