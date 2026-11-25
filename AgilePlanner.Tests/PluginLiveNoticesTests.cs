using AgilePlanner.ApiService.LiveNotices;
using AgilePlanner.ApiService.Resources;
using AgilePlanner.DataAccess.PlannerContext.Data;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using AgilePlanner.PluginSdk;

namespace AgilePlanner.Tests;

/// <summary>
/// A plugin's notices: named for the plugin the host says it is, sent only where the plugin is
/// switched on, and refused when they could not be told to a page.
/// </summary>
public class PluginLiveNoticesTests : IDisposable
{
    private const long ProjectId = 1;

    private readonly ApplicationDbContext _db = InMemoryDb.NewContext(Guid.NewGuid().ToString());

    public PluginLiveNoticesTests()
    {
        _db.Projects.Add(new Project { Id = ProjectId, Name = "Project", Key = "PR", CreatedByName = "tester" });
        _db.SaveChanges();
    }

    public void Dispose() => _db.Dispose();

    [Fact]
    public async Task A_notice_carries_the_plugins_own_name_with_its_topic_and_id()
    {
        var (notices, listener) = await TestNotices.ListenAsync(ProjectId);
        var plugin = new LiveNoticesFactory(notices, new PluginGate(_db)).For(new PluginIdentity("Planning poker", "AgilePlanner.Plugins.PlanningPoker"));

        plugin.Changed(ProjectId, "session", "12");

        Assert.Equal(["plugin:12:changed"], await listener.HeardAsync());
    }

    [Fact]
    public async Task The_notice_names_the_plugin_and_topic_for_a_page_to_filter_on()
    {
        var hub = new LiveNoticeHub();
        using var stream = hub.Open(ProjectId, Guid.NewGuid())!;
        await using var messages = stream.ReadAsync(TimeSpan.FromMinutes(1), TestContext.Current.CancellationToken)
            .GetAsyncEnumerator(TestContext.Current.CancellationToken);
        Assert.True(await messages.MoveNextAsync());
        var plugin = new LiveNoticesFactory(new LiveNoticeBuffer(TestNotices.Bus(hub)), new PluginGate(_db)).For(new PluginIdentity("Jenkins", "AgilePlanner.Plugins.Jenkins"));

        plugin.Changed(ProjectId, "run", "4");

        Assert.True(await messages.MoveNextAsync());
        Assert.Equal("""{"kind":"plugin","id":"4","action":"changed","plugin":"Jenkins","topic":"run"}""", messages.Current.Data);
    }

    [Fact]
    public async Task A_plugin_switched_off_in_the_project_tells_nobody()
    {
        _db.Projects.Single().DisabledPlugins = "Planning poker";
        _db.SaveChanges();
        var (notices, listener) = await TestNotices.ListenAsync(ProjectId);
        var plugin = new LiveNoticesFactory(notices, new PluginGate(_db)).For(new PluginIdentity("Planning poker", "AgilePlanner.Plugins.PlanningPoker"));

        plugin.Changed(ProjectId, "session", "12");

        Assert.Empty(await listener.HeardAsync());
    }

    [Theory]
    [InlineData("")]
    [InlineData("has space")]
    [InlineData("<script>")]
    [InlineData("a-topic-name-much-longer-than-sixty-four-characters-is-not-a-topic-at-all")]
    public void A_topic_that_is_not_a_plain_name_is_refused(string topic)
    {
        var plugin = new LiveNoticesFactory(TestNotices.Buffer(), new PluginGate(_db)).For(new PluginIdentity("Test", "Test"));

        Assert.Throws<ArgumentException>(() => plugin.Changed(ProjectId, topic));
    }

    [Fact]
    public void An_id_longer_than_a_page_needs_is_refused()
    {
        var plugin = new LiveNoticesFactory(TestNotices.Buffer(), new PluginGate(_db)).For(new PluginIdentity("Test", "Test"));

        Assert.Throws<ArgumentException>(() => plugin.Changed(ProjectId, "session", new string('x', 65)));
        Assert.Throws<ArgumentException>(() => plugin.Changed(ProjectId, "session", ""));
    }

    [Fact]
    public async Task A_plugin_gets_its_notifier_from_the_container_bound_to_its_identity()
    {
        var (notices, listener) = await TestNotices.ListenAsync(ProjectId);
        var services = new ServiceCollection();
        services.AddScoped<ILiveNoticesFactory>(_ => new LiveNoticesFactory(notices, new PluginGate(_db)));
        services.AddLiveNotices<TestPlugin>(new PluginIdentity("Test", "AgilePlanner.Plugins.Test"));
        await using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();

        scope.ServiceProvider.GetRequiredService<ILiveNotices<TestPlugin>>().Changed(ProjectId, "thing", "1");

        Assert.Equal(["plugin:1:changed"], await listener.HeardAsync());
    }

    private sealed class TestPlugin : IAgilePlannerPlugin
    {
        public string Name => "Test";
        public void ConfigureServices(IServiceCollection services, Microsoft.Extensions.Configuration.IConfiguration configuration)
        {
        }
    }
}
