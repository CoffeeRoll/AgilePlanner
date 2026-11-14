using AgilePlanner.ApiService.Resources;
using AgilePlanner.ApiService.Services;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using AgilePlanner.Dtos.Planner;
using AgilePlanner.Dtos.Plugins;
using AgilePlanner.PluginSdk;

namespace AgilePlanner.Tests;

/// <summary>
/// The maps that replaced hand-written conversions, where a member has shape work behind it.
/// </summary>
/// <remarks>
/// Each of these was an object initializer in a controller or a service. Moving one into a
/// profile trades a compile-time assignment for configuration, so what the initializer did on
/// purpose (a null kept as null, a secret left out, steps put in order) is pinned here. That
/// every destination member is accounted for is <see cref="ProfileConfigurationTests"/>.
/// </remarks>
public class ConversionProfileTests
{
    private static T Map<T>(object source) => TestMapper.Instance.Map<T>(source);

    // ---- A loaded plugin ----

    [Fact]
    public void A_plugin_that_asks_for_nothing_maps_to_empty_lists_not_a_failure()
    {
        var plugin = new LoadedPlugin("Quiet", typeof(ConversionProfileTests).Assembly, "dir");

        var state = Map<PluginStateDto>(plugin);
        var inProject = Map<ProjectPluginDto>(plugin);

        Assert.Empty(state.RequiredCapabilities);
        Assert.Empty(state.OptionalCapabilities);
        Assert.False(state.RequiresSystemActor);
        Assert.Null(state.CapabilityRationale);
        Assert.False(inProject.RequiresSystemActor);
    }

    [Fact]
    public void A_plugin_states_what_it_asks_for_and_a_three_part_version()
    {
        var plugin = new LoadedPlugin(
            "Loud",
            typeof(ConversionProfileTests).Assembly,
            "dir",
            new PluginCapabilityManifest
            {
                Required = ["cards.read"],
                Optional = ["cards.write"],
                RequiresSystemActor = true,
                Rationale = "To triage.",
            });

        var state = Map<PluginStateDto>(plugin);

        Assert.Equal("Loud", state.Name);
        Assert.Equal(plugin.AssemblyName, state.AssemblyName);
        Assert.Equal(["cards.read"], state.RequiredCapabilities);
        Assert.Equal(["cards.write"], state.OptionalCapabilities);
        Assert.True(state.RequiresSystemActor);
        Assert.Equal("To triage.", state.CapabilityRationale);
        Assert.Equal(2, state.Version!.Count(c => c == '.'));
        Assert.True(Map<ProjectPluginDto>(plugin).RequiresSystemActor);
    }

    // ---- Card fields ----

    private sealed class TriageLike : ICardFieldContributor
    {
        public string Key => "triage";

        public string DisplayName => "Triage";

        public IReadOnlyList<CardFieldDefinition> Fields =>
        [
            new() { Key = "notes", Label = "Notes", Placeholder = "Why" },
            new() { Key = "severity", Label = "Severity", Type = "select", Options = ["low", "high"] },
        ];
    }

    [Fact]
    public void A_contributor_is_named_for_its_package_and_keeps_its_fields_in_order()
    {
        var dto = TestMapper.Instance.Map<ICardFieldContributor, CardFieldContributorDto>(new TriageLike());

        Assert.Equal("triage", dto.Provider);
        Assert.Equal("Triage", dto.ProviderName);
        Assert.Equal(typeof(TriageLike).Assembly.GetName().Name, dto.Package);
        Assert.Equal(["notes", "severity"], dto.Fields.Select(f => f.Key));
        Assert.Equal("select", dto.Fields[1].Type);
        Assert.Equal("Why", dto.Fields[0].Placeholder);
    }

    /// <summary>
    /// The editor tells a select from the rest by whether it has options at all.
    /// </summary>
    [Fact]
    public void A_field_with_no_options_keeps_none_rather_than_gaining_an_empty_list()
    {
        var dto = TestMapper.Instance.Map<ICardFieldContributor, CardFieldContributorDto>(new TriageLike());

        Assert.Null(dto.Fields[0].Options);
        Assert.Equal(["low", "high"], dto.Fields[1].Options);
    }

    // ---- Plugin settings ----

    [Fact]
    public void A_secret_is_reported_as_set_and_its_value_is_left_behind()
    {
        var secret = new PluginSettingsStore.ResolvedSetting(
            new PluginSettingField("token", "Token", PluginSettingKind.Secret),
            "s3cret",
            PluginSettingsStore.PluginSettingSource.System);

        var dto = Map<PluginSettingFieldDto>(secret);

        Assert.Null(dto.Value);
        Assert.True(dto.HasValue);
        Assert.Equal("Secret", dto.Kind);
        Assert.Equal("System", dto.Source);
    }

    [Fact]
    public void A_plain_setting_carries_its_value_and_its_declaration()
    {
        var setting = new PluginSettingsStore.ResolvedSetting(
            new PluginSettingField(
                "url", "Address", PluginSettingKind.Text, PluginSettingScope.Project,
                Required: true, Help: "Where it lives"),
            "https://example.test",
            PluginSettingsStore.PluginSettingSource.Project);

        var dto = Map<PluginSettingFieldDto>(setting);

        Assert.Equal(
            ("url", "Address", "Project", true, "Where it lives", "https://example.test", true),
            (dto.Key, dto.Label, dto.Scope, dto.Required, dto.Help, dto.Value, dto.HasValue));
        Assert.Empty(dto.Options);
    }

    // ---- The catalog ----

    [Fact]
    public void A_catalog_plugin_with_no_usable_version_offers_none()
    {
        var plugin = new PluginCatalogReader.CatalogPlugin(
            "Agile.Triage", "Triage", "Sorts bugs", Source: null, "Local", Publisher: null, Versions: []);

        var dto = Map<AvailablePluginDto>(plugin);

        Assert.Equal(("Agile.Triage", "Triage", "Local"), (dto.Id, dto.Name, dto.CatalogName));
        Assert.Null(dto.LatestCompatibleVersion);
        Assert.Empty(dto.Versions);
    }

    // ---- A plugin's frontend ----

    [Fact]
    public void A_frontend_entry_is_where_the_bundle_is_served_from()
    {
        var manifest = new FrontendPluginManifest { Id = "jenkins", Entry = "index-abc.js", Sdk = "^3" };

        var dto = Map<FrontendPluginDto>(manifest);

        Assert.Equal("/api/v1/plugins/jenkins/web/index-abc.js", dto.Entry);
        Assert.Equal(("jenkins", "^3", "", ""), (dto.Id, dto.Sdk, dto.Integrity, dto.Version));
    }

    // ---- Test runs and steps ----

    [Fact]
    public void A_run_carries_its_ref_its_start_and_its_steps_in_order()
    {
        var started = new DateTime(2026, 11, 14, 9, 0, 0, DateTimeKind.Utc);
        var run = new TestRun
        {
            Id = 5,
            Number = 12,
            CreatedAt = started,
            CreatedByName = "tester",
            Steps =
            [
                new TestRunStep { Id = 2, Position = 2, Description = "second", Status = "passed" },
                new TestRunStep { Id = 1, Position = 1, Description = "first", Notes = "ok" },
            ],
        };

        var dto = Map<TestRunDto>(run);

        Assert.Equal(("RUN-12", started, "tester"), (dto.RefCode, dto.StartedAt, dto.CreatedByName));
        Assert.Equal(["first", "second"], dto.Steps!.Select(s => s.Description));
        Assert.Equal(("passed", "ok"), (dto.Steps![1].Status, dto.Steps[0].Notes));
    }

    [Fact]
    public void A_step_read_from_a_set_with_nothing_written_is_empty_not_null()
    {
        var dto = Map<TestPlanStepDto>(new TestStepSetContent(null, null, "note", null));

        Assert.Equal(("", "", "note"), (dto.Description, dto.ExpectedResult, dto.Notes));
        Assert.Null(dto.TestStepTemplateId);
    }

    // ---- Resources ----

    [Fact]
    public void A_search_hit_carries_its_input_and_the_resource_it_would_attach()
    {
        var hit = new ResourceSearchHit
        {
            Input = "repo#12",
            Descriptor = new ResourceDescriptor
            {
                Provider = "gitea", Kind = "issue", Uri = "gitea:issue:12", Title = "A bug",
            },
        };

        var dto = Map<ResourceSearchResultDto>(hit);

        Assert.Equal("repo#12", dto.Input);
        Assert.Equal(("gitea", "issue", "A bug", 0L), (dto.Resource.Provider, dto.Resource.Kind, dto.Resource.Title, dto.Resource.Id));
    }

    // ---- Programs ----

    [Fact]
    public void A_timeline_item_takes_its_type_and_whether_it_is_done_from_the_card()
    {
        var card = new Card
        {
            Id = 9,
            ProjectId = 3,
            Number = 4,
            Title = "Ship it",
            CardTypeId = (long)CardType.Milestone,
            CompletedAt = DateTime.UtcNow,
        };

        var dto = Map<ProgramTimelineItemDto>(card);

        Assert.Equal((9L, 3L, 4, "Ship it"), (dto.CardId, dto.ProjectId, dto.Number, dto.Title));
        Assert.Equal((int)CardType.Milestone, dto.Type);
        Assert.True(dto.Completed);
    }

    [Fact]
    public void A_program_child_says_whether_it_is_itself_a_program()
    {
        var child = new Project { Id = 2, Name = "Apollo", Key = "APO", Type = ProjectType.Program };

        var dto = Map<ProgramChildDto>(child);

        Assert.Equal((2L, "Apollo", "APO", true), (dto.ProjectId, dto.Name, dto.Key, dto.IsProgram));
    }
}
