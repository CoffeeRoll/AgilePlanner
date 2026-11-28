using System;
using System.Collections.Generic;
using System.Net.ServerSentEvents;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.LiveNotices;

/// <summary>
/// One reader's open stream on a project: the notices waiting to be written to them, and the
/// messages they are written as.
/// </summary>
public sealed class LiveStream : IDisposable
{
    /// <summary>A notice of one change.</summary>
    public const string ChangeEvent = "change";

    /// <summary>Notices were dropped, so the page should reload everything it shows.</summary>
    public const string ResyncEvent = "resync";

    /// <summary>Sent when nothing else has been for a while, so a quiet stream is not a dead one.</summary>
    public const string HeartbeatEvent = "heartbeat";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private readonly LiveNoticeHub _hub;
    private readonly Channel<LiveNotice> _queue = Channel.CreateBounded<LiveNotice>(
        new BoundedChannelOptions(LiveNoticeHub.QueueLength) { SingleReader = true, FullMode = BoundedChannelFullMode.Wait });
    private int _overflowed;

    internal LiveStream(LiveNoticeHub hub, long projectId, Guid userId)
    {
        _hub = hub;
        ProjectId = projectId;
        UserId = userId;
    }

    public long ProjectId { get; }
    public Guid UserId { get; }

    /// <summary>
    /// Queues a notice for this reader. A full queue is not waited on: the notice is dropped and
    /// the reader is owed a resync instead, so a slow connection cannot hold up the publisher or
    /// grow the server's memory.
    /// </summary>
    internal void Offer(LiveNotice notice)
    {
        if (!_queue.Writer.TryWrite(notice))
        {
            Interlocked.Exchange(ref _overflowed, 1);
        }
    }

    /// <summary>
    /// Ends the stream once what is queued has been written.
    /// </summary>
    internal void Close() => _queue.Writer.TryComplete();

    /// <summary>
    /// The messages to write, until the stream is closed or <paramref name="cancel"/> fires: a
    /// heartbeat at once, so the page knows the stream works, then each notice as it arrives, and
    /// a heartbeat after every <paramref name="heartbeat"/> with nothing else to say.
    /// </summary>
    /// <remarks>
    /// Cancellation ends the stream quietly rather than throwing. It is how a stream ends on time
    /// (the reader's token expired), and an exception there would be logged as a failure.
    /// </remarks>
    public async IAsyncEnumerable<SseItem<string>> ReadAsync(TimeSpan heartbeat, [EnumeratorCancellation] CancellationToken cancel)
    {
        yield return Heartbeat();
        var reader = _queue.Reader;
        while (true)
        {
            var next = await WaitAsync(reader, heartbeat, cancel);
            if (next == Wait.Closed)
            {
                yield break;
            }
            if (next == Wait.Quiet)
            {
                yield return Heartbeat();
                continue;
            }
            if (Interlocked.Exchange(ref _overflowed, 0) == 1)
            {
                while (reader.TryRead(out _))
                {
                }
                yield return new SseItem<string>("{}", ResyncEvent);
                continue;
            }
            while (reader.TryRead(out var notice))
            {
                yield return new SseItem<string>(JsonSerializer.Serialize(notice, Json), ChangeEvent);
            }
        }
    }

    public void Dispose()
    {
        _hub.Remove(this);
        Close();
    }

    private static SseItem<string> Heartbeat() => new("{}", HeartbeatEvent);

    private enum Wait
    {
        Ready,
        Quiet,
        Closed,
    }

    private static async Task<Wait> WaitAsync(ChannelReader<LiveNotice> reader, TimeSpan heartbeat, CancellationToken cancel)
    {
        using var quiet = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        quiet.CancelAfter(heartbeat);
        try
        {
            return await reader.WaitToReadAsync(quiet.Token) ? Wait.Ready : Wait.Closed;
        }
        catch (OperationCanceledException)
        {
            return cancel.IsCancellationRequested ? Wait.Closed : Wait.Quiet;
        }
    }
}
