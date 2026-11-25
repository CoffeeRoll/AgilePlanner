using System.Net.ServerSentEvents;
using AgilePlanner.ApiService.LiveNotices;
using Microsoft.AspNetCore.Http;

namespace AgilePlanner.Tests;

/// <summary>
/// A notice must not reach a page before the change it names is committed, or the page reloads,
/// reads the old data, and believes it is up to date. These hold the request-scoped buffer and its
/// middleware to that.
/// </summary>
public class LiveNoticeBufferTests
{
    private static readonly Guid Reader = Guid.Parse("00000000-0000-0000-0000-00000000000a");

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static LiveNotice Card(int id) => new() { Kind = LiveNoticeKinds.Card, Id = id.ToString(), Action = "updated" };

    [Fact]
    public async Task A_request_that_succeeds_sends_its_notices_when_it_has_answered_and_not_before()
    {
        var (hub, buffer, listener) = await SetupAsync();
        List<string> heardDuring = [];

        await Run(buffer, async http =>
        {
            buffer.Add(1, Card(42));
            heardDuring = await HeardAsync(listener);
            http.Response.StatusCode = StatusCodes.Status200OK;
        });

        Assert.Empty(heardDuring);
        Assert.Equal(["42"], Ids(await HeardAsync(listener)));
        GC.KeepAlive(hub);
    }

    [Theory]
    [InlineData(StatusCodes.Status400BadRequest)]
    [InlineData(StatusCodes.Status409Conflict)]
    [InlineData(StatusCodes.Status500InternalServerError)]
    public async Task A_request_that_fails_sends_nothing(int status)
    {
        var (_, buffer, listener) = await SetupAsync();

        await Run(buffer, http =>
        {
            buffer.Add(1, Card(42));
            http.Response.StatusCode = status;
            return Task.CompletedTask;
        });

        Assert.Empty(await HeardAsync(listener));
    }

    [Fact]
    public async Task A_request_that_throws_sends_nothing()
    {
        var (_, buffer, listener) = await SetupAsync();

        await Assert.ThrowsAsync<InvalidOperationException>(() => Run(buffer, _ =>
        {
            buffer.Add(1, Card(42));
            throw new InvalidOperationException("the save failed");
        }));

        Assert.Empty(await HeardAsync(listener));
    }

    [Fact]
    public async Task The_same_change_raised_twice_in_one_request_is_sent_once()
    {
        var (_, buffer, listener) = await SetupAsync();

        await Run(buffer, _ =>
        {
            buffer.Add(1, Card(42));
            buffer.Add(1, Card(42));
            buffer.Add(1, Card(43));
            return Task.CompletedTask;
        });

        Assert.Equal(["42", "43"], Ids(await HeardAsync(listener)));
    }

    [Fact]
    public async Task Notices_carry_the_id_of_the_tab_that_caused_them()
    {
        var (_, buffer, listener) = await SetupAsync();

        await Run(buffer, _ =>
        {
            buffer.Add(1, Card(42));
            return Task.CompletedTask;
        }, clientId: "3f9c2a1e-77aa-4e0b-9c1d-2b8e6f0a5d11");

        Assert.Contains("\"origin\":\"3f9c2a1e-77aa-4e0b-9c1d-2b8e6f0a5d11\"", Assert.Single(await HeardAsync(listener)));
    }

    [Theory]
    [InlineData("<script>")]
    [InlineData("a b")]
    [InlineData("an-id-far-longer-than-any-tab-would-send-0123456789-0123456789-0123456789")]
    public async Task A_tab_id_that_is_not_a_plain_id_is_not_passed_on(string clientId)
    {
        var (_, buffer, listener) = await SetupAsync();

        await Run(buffer, _ =>
        {
            buffer.Add(1, Card(42));
            return Task.CompletedTask;
        }, clientId);

        Assert.DoesNotContain("origin", Assert.Single(await HeardAsync(listener)));
    }

    [Fact]
    public async Task Outside_a_request_a_notice_is_sent_at_once()
    {
        var (_, buffer, listener) = await SetupAsync();

        buffer.Add(1, Card(42));

        Assert.Equal(["42"], Ids(await HeardAsync(listener)));
    }

    /// <summary>
    /// A buffer, and a reader listening on project 1 who has had the opening heartbeat.
    /// </summary>
    private static async Task<(LiveNoticeHub Hub, LiveNoticeBuffer Buffer, IAsyncEnumerator<SseItem<string>> Listener)> SetupAsync()
    {
        var hub = new LiveNoticeHub();
        var listener = hub.Open(1, Reader)!.ReadAsync(TimeSpan.FromMilliseconds(150), Cancel).GetAsyncEnumerator(Cancel);
        Assert.True(await listener.MoveNextAsync());
        Assert.Equal(LiveStream.HeartbeatEvent, listener.Current.EventType);
        return (hub, new LiveNoticeBuffer(TestNotices.Bus(hub)), listener);
    }

    private static Task Run(LiveNoticeBuffer buffer, Func<HttpContext, Task> endpoint, string? clientId = null)
    {
        var http = new DefaultHttpContext();
        if (clientId is not null)
        {
            http.Request.Headers[LiveNoticeMiddleware.ClientIdHeader] = clientId;
        }
        return new LiveNoticeMiddleware(_ => endpoint(http)).InvokeAsync(http, buffer);
    }

    /// <summary>
    /// The changes the listener hears until it next goes quiet.
    /// </summary>
    private static async Task<List<string>> HeardAsync(IAsyncEnumerator<SseItem<string>> listener)
    {
        List<string> heard = [];
        while (await listener.MoveNextAsync() && listener.Current.EventType != LiveStream.HeartbeatEvent)
        {
            heard.Add(listener.Current.Data);
        }
        return heard;
    }

    private static List<string> Ids(List<string> heard) =>
        heard.Select(h => System.Text.Json.JsonDocument.Parse(h).RootElement.GetProperty("id").GetString()!).ToList();
}
