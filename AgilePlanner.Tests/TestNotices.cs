using System.Net.ServerSentEvents;
using AgilePlanner.ApiService.LiveNotices;

namespace AgilePlanner.Tests;

/// <summary>
/// Live notices for tests: a buffer for a service whose test does not listen, and a listener for
/// one that does.
/// </summary>
internal static class TestNotices
{
    /// <summary>
    /// A buffer on a hub with nobody connected, so every notice goes nowhere.
    /// </summary>
    public static LiveNoticeBuffer Buffer() => new(Bus(new LiveNoticeHub()));

    /// <summary>
    /// The in-process bus, delivering to this hub alone.
    /// </summary>
    public static ILiveNoticeBus Bus(LiveNoticeHub hub) =>
        new InProcessLiveNoticeBus([hub], Microsoft.Extensions.Logging.Abstractions.NullLogger<InProcessLiveNoticeBus>.Instance);

    /// <summary>
    /// A buffer, and a reader listening on one project through the same hub. Nothing is held, as
    /// outside a request, so each notice is heard as it is raised.
    /// </summary>
    public static async Task<(LiveNoticeBuffer Buffer, Listener Listener)> ListenAsync(long projectId)
    {
        var hub = new LiveNoticeHub();
        var messages = hub.Open(projectId, Guid.NewGuid())!
            .ReadAsync(TimeSpan.FromMilliseconds(150), TestContext.Current.CancellationToken)
            .GetAsyncEnumerator(TestContext.Current.CancellationToken);
        Assert.True(await messages.MoveNextAsync());
        Assert.Equal(LiveStream.HeartbeatEvent, messages.Current.EventType);
        return (new LiveNoticeBuffer(Bus(hub)), new Listener(messages));
    }

    internal sealed class Listener(IAsyncEnumerator<SseItem<string>> messages)
    {
        /// <summary>
        /// The changes heard until the stream next goes quiet, as "kind:id:action".
        /// </summary>
        public async Task<List<string>> HeardAsync()
        {
            List<string> heard = [];
            while (await messages.MoveNextAsync() && messages.Current.EventType != LiveStream.HeartbeatEvent)
            {
                var notice = System.Text.Json.JsonDocument.Parse(messages.Current.Data).RootElement;
                var id = notice.TryGetProperty("id", out var value) ? value.GetString() : "";
                heard.Add($"{notice.GetProperty("kind").GetString()}:{id}:{notice.GetProperty("action").GetString()}");
            }
            return heard;
        }
    }
}
