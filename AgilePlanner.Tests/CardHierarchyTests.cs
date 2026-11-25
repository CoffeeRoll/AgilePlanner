using AgilePlanner.ApiService.Services;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;

namespace AgilePlanner.Tests;

/// <summary>
/// The one rule for what may hold what (Specs/CardHierarchy.md, "One parent"): a container holds
/// lower levels in its own project, and the same level or lower across a program boundary when
/// its scope reaches programs; an allowed-children list narrows that; work and markers hold
/// nothing.
/// </summary>
public class CardHierarchyTests
{
    private static CardTypeInfo Type(CardType t) => BuiltInCardTypes.For(t);

    private static CardTypeInfo Feature => BuiltInCardTypes.For(BuiltInCardTypes.FeatureContainerId)!;

    private static bool InProject(CardTypeInfo child, CardTypeInfo parent) =>
        CardHierarchy.CanParent(child, parent, ParentPlace.SameProject);

    [Fact]
    public void Work_goes_in_a_feature_a_feature_in_an_epic()
    {
        Assert.True(InProject(Type(CardType.Story), Feature));
        Assert.True(InProject(Feature, Type(CardType.Epic)));
    }

    /// <summary>
    /// Skip-level is allowed: most projects will not use features for everything.
    /// </summary>
    [Fact]
    public void Work_may_skip_a_level_and_go_straight_in_an_epic()
    {
        Assert.True(InProject(Type(CardType.Bug), Type(CardType.Epic)));
    }

    [Fact]
    public void Nothing_goes_under_a_work_item_or_a_marker()
    {
        Assert.False(InProject(Type(CardType.Subtask), Type(CardType.Task)));
        Assert.False(InProject(Type(CardType.Task), Type(CardType.Story)));
        Assert.False(InProject(Type(CardType.Task), Type(CardType.Milestone)));
    }

    [Fact]
    public void Inside_a_project_a_container_holds_only_lower_levels()
    {
        Assert.False(InProject(Type(CardType.Epic), Type(CardType.Epic)));
        Assert.False(InProject(Type(CardType.Epic), Feature));
    }

    /// <summary>
    /// A program epic holds epics and program epics, by its allowed-children list, so a feature
    /// or a story cannot go straight under one even though its level is higher.
    /// </summary>
    [Fact]
    public void An_allowed_children_list_narrows_what_a_container_holds()
    {
        var programEpic = Type(CardType.ProgramEpic);
        Assert.True(CardHierarchy.CanParent(Type(CardType.Epic), programEpic, ParentPlace.ParentProgram));
        Assert.False(CardHierarchy.CanParent(Feature, programEpic, ParentPlace.ParentProgram));
        Assert.False(CardHierarchy.CanParent(Type(CardType.Story), programEpic, ParentPlace.ParentProgram));
    }

    /// <summary>
    /// A program epic in a child program sits under one in its parent program: the same level,
    /// which is only allowed across the boundary, and only for a type whose scope reaches programs.
    /// </summary>
    [Fact]
    public void Across_a_program_boundary_the_same_level_is_allowed_for_a_program_scoped_parent()
    {
        var programEpic = Type(CardType.ProgramEpic);
        Assert.True(CardHierarchy.CanParent(programEpic, programEpic, ParentPlace.ParentProgram));
        Assert.False(CardHierarchy.CanParent(programEpic, programEpic, ParentPlace.SameProject));

        // An epic's scope is projects, so it is no parent for a card of a child project.
        Assert.False(CardHierarchy.CanParent(Feature, Type(CardType.Epic), ParentPlace.ParentProgram));
    }

    [Fact]
    public void A_parent_anywhere_but_the_project_or_its_program_is_no_parent()
    {
        Assert.False(CardHierarchy.CanParent(Type(CardType.Epic), Type(CardType.ProgramEpic), ParentPlace.Elsewhere));
        Assert.False(CardHierarchy.CanParent(Type(CardType.Story), Type(CardType.Epic), ParentPlace.Elsewhere));
    }

    /// <summary>
    /// A milestone may mark a container's work in its own project, and counts as nothing there.
    /// </summary>
    [Fact]
    public void A_marker_goes_under_a_container_of_its_own_project_only()
    {
        Assert.True(InProject(Type(CardType.Milestone), Type(CardType.Epic)));
        Assert.False(CardHierarchy.CanParent(Type(CardType.Milestone), Type(CardType.ProgramEpic), ParentPlace.ParentProgram));
    }

    [Fact]
    public void A_custom_container_holds_lower_levels_like_any_other()
    {
        var initiative = new CardTypeDefinition
        {
            Id = 1000, ProjectId = 1, Name = "Initiative", LevelId = BuiltInHierarchyLevels.EpicId,
        }.ToInfo(BuiltInHierarchyLevels.All.Single(l => l.Id == BuiltInHierarchyLevels.EpicId), []);

        Assert.True(InProject(Type(CardType.Task), initiative));
        Assert.True(InProject(Feature, initiative));
        Assert.False(InProject(Type(CardType.Epic), initiative));
    }
}
