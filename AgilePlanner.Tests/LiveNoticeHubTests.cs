using System.Net.ServerSentEvents;
using AgilePlanner.ApiService.LiveNotices;

namespace AgilePlanner.Tests;

/// <summary>
/// The hub decides who hears of a change and protects the server from readers that cannot keep
/// up. Each of those is a way for a live page to be silently wrong, so each is tried here.
/// </summary>
public class LiveNoticeHubTests
{
    private static readonly Guid Alice = Guid.Parse("00000000-0000-0000-0000-00000000000a");
    private static readonly Guid Bob = Guid.Parse("00000000-0000-0000-0000-00000000000b");
    private static readonly TimeSpan Quiet = TimeSpan.FromMinutes(5);

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static LiveNotice Card(int id) => new() { Kind = LiveNoticeKinds.Card, Id = id.ToString(), Action = "updated" };

    [Fact]
    public async Task A_stream_opens_with_a_heartbeat()
    {
        var hub = new LiveNoticeHub();
        using var stream = hub.Open(1, Alice)!;
        await using var messages = stream.ReadAsync(Quiet, Cancel).GetAsyncEnumerator(Cancel);

        Assert.Equal(LiveStream.HeartbeatEvent, (await NextAsync(messages)).EventType);
    }

    [Fact]
    public async Task A_notice_reaches_the_streams_on_its_project_and_no_others()
    {
        var hub = new LiveNoticeHub();
        using var here = hub.Open(1, Alice)!;
        using var alsoHere = hub.Open(1, Bob)!;
        using var elsewhere = hub.Open(2, Alice)!;
        await using var a = Opened(here);
        await using var b = Opened(alsoHere);
        await using var c = Opened(elsewhere);
        await NextAsync(a);
        await NextAsync(b);
        await NextAsync(c);

        hub.Deliver(1, [Card(42)]);

        Assert.Contains("\"id\":\"42\"", (await NextAsync(a)).Data);
        Assert.Contains("\"id\":\"42\"", (await NextAsync(b)).Data);
        var pending = c.MoveNextAsync().AsTask();
        await Task.Delay(100, Cancel);
        Assert.False(pending.IsCompleted, "A stream on another project heard of the change.");

        // Ended before it is disposed: an iterator cannot be disposed while it is waiting.
        elsewhere.Dispose();
        Assert.False(await pending);
    }

    [Fact]
    public async Task A_notice_says_what_changed_and_nothing_more()
    {
        var hub = new LiveNoticeHub();
        using var stream = hub.Open(1, Alice)!;
        await using var messages = Opened(stream);
        await NextAsync(messages);

        hub.Deliver(1, [Card(42) with { Origin = "tab-1" }]);

        var message = await NextAsync(messages);
        Assert.Equal(LiveStream.ChangeEvent, message.EventType);
        Assert.Equal("""{"kind":"card","id":"42","action":"updated","origin":"tab-1"}""", message.Data);
    }

    [Fact]
    public async Task A_quiet_stream_keeps_beating()
    {
        var hub = new LiveNoticeHub();
        using var stream = hub.Open(1, Alice)!;
        await using var messages = stream.ReadAsync(TimeSpan.FromMilliseconds(50), Cancel).GetAsyncEnumerator(Cancel);

        Assert.Equal(LiveStream.HeartbeatEvent, (await NextAsync(messages)).EventType);
        Assert.Equal(LiveStream.HeartbeatEvent, (await NextAsync(messages)).EventType);
        Assert.Equal(LiveStream.HeartbeatEvent, (await NextAsync(messages)).EventType);
    }

    [Fact]
    public async Task A_reader_who_falls_behind_is_told_to_reload_instead_of_queueing_without_end()
    {
        var hub = new LiveNoticeHub();
        using var stream = hub.Open(1, Alice)!;
        await using var messages = Opened(stream);
        await NextAsync(messages);

        hub.Deliver(1, Enumerable.Range(1, LiveNoticeHub.QueueLength + 50).Select(Card).ToList());

        Assert.Equal(LiveStream.ResyncEvent, (await NextAsync(messages)).EventType);
        hub.Deliver(1, [Card(7)]);
        Assert.Contains("\"id\":\"7\"", (await NextAsync(messages)).Data);
    }

    [Fact]
    public async Task Closing_a_users_streams_ends_each_of_them_and_no_one_elses()
    {
        var hub = new LiveNoticeHub();
        using var aliceHere = hub.Open(1, Alice)!;
        using var aliceThere = hub.Open(2, Alice)!;
        using var bob = hub.Open(1, Bob)!;
        await using var a1 = Opened(aliceHere);
        await using var a2 = Opened(aliceThere);
        await using var b = Opened(bob);
        await NextAsync(a1);
        await NextAsync(a2);
        await NextAsync(b);

        hub.CloseUser(Alice);

        Assert.False(await a1.MoveNextAsync());
        Assert.False(await a2.MoveNextAsync());
        hub.Deliver(1, [Card(1)]);
        Assert.Contains("\"id\":\"1\"", (await NextAsync(b)).Data);
    }

    [Fact]
    public async Task Stopping_ends_every_stream()
    {
        var hub = new LiveNoticeHub();
        using var one = hub.Open(1, Alice)!;
        using var two = hub.Open(2, Bob)!;
        await using var a = Opened(one);
        await using var b = Opened(two);
        await NextAsync(a);
        await NextAsync(b);

        hub.CloseAll();

        Assert.False(await a.MoveNextAsync());
        Assert.False(await b.MoveNextAsync());
    }

    [Fact]
    public async Task A_stream_whose_time_is_up_ends_without_an_error()
    {
        var hub = new LiveNoticeHub();
        using var stream = hub.Open(1, Alice)!;
        using var expiry = CancellationTokenSource.CreateLinkedTokenSource(Cancel);
        await using var messages = stream.ReadAsync(Quiet, expiry.Token).GetAsyncEnumerator(Cancel);
        await NextAsync(messages);

        expiry.Cancel();

        Assert.False(await messages.MoveNextAsync());
    }

    [Fact]
    public void A_user_holds_a_limited_number_of_streams_and_a_closed_one_frees_its_place()
    {
        var hub = new LiveNoticeHub();
        var streams = Enumerable.Range(0, LiveNoticeHub.StreamsPerUser).Select(_ => hub.Open(1, Alice)).ToList();
        Assert.All(streams, Assert.NotNull);

        Assert.Null(hub.Open(2, Alice));
        Assert.NotNull(hub.Open(1, Bob));

        streams[0]!.Dispose();
        Assert.NotNull(hub.Open(1, Alice));
    }

    [Fact]
    public void A_disposed_stream_hears_nothing_more()
    {
        var hub = new LiveNoticeHub();
        var stream = hub.Open(1, Alice)!;
        stream.Dispose();

        Assert.Equal(0, hub.Count);
        hub.Deliver(1, [Card(1)]);
    }

    private static IAsyncEnumerator<SseItem<string>> Opened(LiveStream stream) =>
        stream.ReadAsync(Quiet, Cancel).GetAsyncEnumerator(Cancel);

    private static async Task<SseItem<string>> NextAsync(IAsyncEnumerator<SseItem<string>> messages)
    {
        var next = messages.MoveNextAsync().AsTask();
        var finished = await Task.WhenAny(next, Task.Delay(TimeSpan.FromSeconds(5), Cancel));
        Assert.True(finished == next, "No message arrived.");
        Assert.True(await next, "The stream ended.");
        return messages.Current;
    }
}
