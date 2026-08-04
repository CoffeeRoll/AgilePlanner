using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;

namespace AgilePlanner.Tests;

/// <summary>
/// Pins the built-in card-type capabilities (Specs/CardTypes.md) at their source,
/// <see cref="BuiltInCardTypes"/>, plus the base-kind presets a custom type is created from.
/// Behavior across the app is gated by these, so a silent drift would quietly change what can be
/// scheduled, contained, or shown on the timeline. (The catalog only layers per-project custom
/// types on top of this table — those need a database, so they're covered by integration.)
/// </summary>
public class CardTypeCatalogTests
{
    [Theory]
    [InlineData(CardType.Task)]
    [InlineData(CardType.Bug)]
    [InlineData(CardType.Story)]
    [InlineData(CardType.Feature)]
    public void Work_items_are_schedulable_and_not_markers(CardType type)
    {
        var info = BuiltInCardTypes.For(type);
        Assert.True(info.Schedulable);
        Assert.False(info.TimelineMarker);
    }

    [Fact]
    public void Task_can_contain_children_other_leaf_work_items_cannot()
    {
        Assert.True(BuiltInCardTypes.For(CardType.Task).CanContainChildren);   // subtasks
        Assert.False(BuiltInCardTypes.For(CardType.Bug).CanContainChildren);
        Assert.False(BuiltInCardTypes.For(CardType.Story).CanContainChildren);
    }

    [Theory]
    [InlineData(CardType.Epic)]
    [InlineData(CardType.ProgramEpic)]
    public void Containers_are_not_schedulable_but_contain_and_roll_up(CardType type)
    {
        var info = BuiltInCardTypes.For(type);
        Assert.False(info.Schedulable);
        Assert.False(info.TimelineMarker);
        Assert.True(info.CanContainChildren);
        Assert.True(info.RollUpCompletion);
    }

    [Fact]
    public void Milestone_is_a_marker_neither_schedulable_nor_a_container()
    {
        var info = BuiltInCardTypes.For(CardType.Milestone);
        Assert.True(info.TimelineMarker);
        Assert.False(info.Schedulable);
        Assert.False(info.CanContainChildren);
        Assert.Null(info.Level);
    }

    [Fact]
    public void Levels_descend_ProgramEpic_over_Epic_over_work_items()
    {
        var task = BuiltInCardTypes.For(CardType.Task).Level;
        var epic = BuiltInCardTypes.For(CardType.Epic).Level;
        var programEpic = BuiltInCardTypes.For(CardType.ProgramEpic).Level;

        Assert.True(task < epic);
        Assert.True(epic < programEpic);
    }

    [Fact]
    public void Built_in_ids_equal_their_enum_values_so_existing_cards_map_cleanly()
    {
        Assert.All(BuiltInCardTypes.All, t => Assert.Equal((long)t.Type!.Value, t.Id));
        Assert.True(BuiltInCardTypes.IsBuiltInId((long)CardType.Epic));
        Assert.False(BuiltInCardTypes.IsBuiltInId(1000)); // a custom id
        Assert.All(BuiltInCardTypes.All, t => Assert.True(t.IsBuiltIn));
    }

    [Theory]
    [InlineData(CardTypeKind.WorkItem, true, false, false)]
    [InlineData(CardTypeKind.Container, false, false, true)]
    [InlineData(CardTypeKind.Marker, false, true, false)]
    public void Base_kind_presets_the_capabilities_a_custom_type_is_created_with(
        CardTypeKind kind, bool schedulable, bool marker, bool canContain)
    {
        var (s, m, c, _, _) = CardTypeDefinition.Defaults(kind);
        Assert.Equal(schedulable, s);
        Assert.Equal(marker, m);
        Assert.Equal(canContain, c);
    }

    [Fact]
    public void Custom_definition_resolves_to_a_non_built_in_info_carrying_its_row_id()
    {
        var def = new CardTypeDefinition { Id = 1000, Name = "Spike", Color = "#123456", Kind = CardTypeKind.WorkItem, Schedulable = true, Level = 10 };
        var info = def.ToInfo();
        Assert.False(info.IsBuiltIn);
        Assert.Null(info.Type);
        Assert.Equal(1000, info.Id);
        Assert.Equal("Spike", info.Name);
        Assert.True(info.Schedulable);
    }
}
