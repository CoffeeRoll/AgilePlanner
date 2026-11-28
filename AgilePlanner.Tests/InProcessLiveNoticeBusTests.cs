using AgilePlanner.ApiService;
using AgilePlanner.ApiService.LiveNotices;
using Microsoft.Extensions.Logging.Abstractions;

namespace AgilePlanner.Tests;

/// <summary>
/// The bus is what lets a notice reach every way a reader can be connected, and later every
/// replica, without anything that raises one knowing. These hold the in-process bus, and the way
/// the host wires it, to that.
/// </summary>
public class InProcessLiveNoticeBusTests
{
    private static readonly LiveNotice Card = new() { Kind = LiveNoticeKinds.Card, Id = "42", Action = "updated" };

    [Fact]
    public void A_notice_reaches_every_sink()
    {
        var first = new RecordingSink();
        var second = new RecordingSink();

        Bus(first, second).Publish(7, [Card]);

        Assert.Equal([(7L, Card)], first.Delivered);
        Assert.Equal([(7L, Card)], second.Delivered);
    }

    [Fact]
    public void A_sink_that_fails_keeps_the_notice_from_no_other_and_fails_nothing()
    {
        var after = new RecordingSink();

        Bus(new FailingSink(), after).Publish(7, [Card]);

        Assert.Equal([(7L, Card)], after.Delivered);
    }

    [Fact]
    public void An_empty_batch_bothers_no_sink()
    {
        var sink = new RecordingSink();

        Bus(sink).Publish(7, []);

        Assert.Empty(sink.Delivered);
    }

    [Fact]
    public void The_host_delivers_through_the_server_sent_events_hub_by_way_of_the_bus()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddLiveNotices();
        using var provider = services.BuildServiceProvider();

        var hub = provider.GetRequiredService<LiveNoticeHub>();
        Assert.IsType<InProcessLiveNoticeBus>(provider.GetRequiredService<ILiveNoticeBus>());
        Assert.Same(hub, Assert.Single(provider.GetServices<ILiveNoticeSink>()));
    }

    private static InProcessLiveNoticeBus Bus(params ILiveNoticeSink[] sinks) =>
        new(sinks, NullLogger<InProcessLiveNoticeBus>.Instance);

    private sealed class RecordingSink : ILiveNoticeSink
    {
        public List<(long, LiveNotice)> Delivered { get; } = [];

        public void Deliver(long projectId, IReadOnlyCollection<LiveNotice> notices) =>
            Delivered.AddRange(notices.Select(n => (projectId, n)));
    }

    private sealed class FailingSink : ILiveNoticeSink
    {
        public void Deliver(long projectId, IReadOnlyCollection<LiveNotice> notices) =>
            throw new InvalidOperationException("this transport is down");
    }
}
