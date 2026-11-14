using AgilePlanner.ApiService.Repositories;
using AgilePlanner.ApiService.Services;
using AgilePlanner.DataAccess.PlannerContext.Data;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using AgilePlanner.Dtos.Planner;
using Microsoft.Extensions.Logging.Abstractions;

namespace AgilePlanner.Tests;

/// <summary>
/// Starting a manual test run, and the completion stamp it carries afterwards.
/// </summary>
/// <remarks>
/// A run is a record of what somebody actually executed, and the plan it came from is a living
/// document that will be edited afterwards. So the run copies the plan's steps at the moment it
/// starts rather than pointing at them. Nothing enforces that: it is a projection in one method,
/// and if it were ever changed to read the plan live, every historical run would silently start
/// describing a procedure that was never run. The failure leaves no trace, which is the argument
/// for pinning it.
///
/// The same goes for the completion stamp. It is set by an expression that has to distinguish
/// finishing, reopening, and finishing again, and a run that claims a finish time while still in
/// progress is a record that reads as evidence.
/// </remarks>
public class TestRunSnapshotTests : IDisposable
{
    private const long ProjectId = 1;

    private readonly ApplicationDbContext _db = InMemoryDb.NewContext(Guid.NewGuid().ToString());

    public void Dispose() => _db.Dispose();

    private TestPlanService NewPlanService() => new(
        new TestPlanRepository(_db),
        new TestStepTemplateRepository(_db),
        new TestRunRepository(_db),
        NullLogger<TestPlanService>.Instance,
        TestMapper.Instance);

    private TestRunService NewService() => new(
        new TestRunRepository(_db),
        new TestPlanRepository(_db),
        NewPlanService(),
        TestMapper.Instance,
        NullLogger<TestRunService>.Instance);

    private TestPlan AddPlan(int number = 1)
    {
        var plan = new TestPlan
        {
            ProjectId = ProjectId,
            Number = number,
            Title = "Login works",
            CreatedByName = "tester",
        };
        _db.Set<TestPlan>().Add(plan);
        _db.SaveChanges();
        return plan;
    }

    /// <summary>
    /// An inline step: the plan holds its own content.
    /// </summary>
    private TestPlanStep AddStep(TestPlan plan, int position, string description)
    {
        var step = new TestPlanStep
        {
            TestPlanId = plan.Id,
            Position = position,
            Description = description,
            ExpectedResult = "It works",
        };
        _db.Set<TestPlanStep>().Add(step);
        _db.SaveChanges();
        return step;
    }

    /// <summary>
    /// A reference entry: the plan points at a reusable set whose steps are expanded live, so
    /// editing the set changes what a run started afterwards executes.
    /// </summary>
    private TestStepTemplate AddSetReference(TestPlan plan, int position, params string[] descriptions)
    {
        var set = new TestStepTemplate
        {
            ProjectId = ProjectId,
            Number = 1,
            Name = "Sign in",
            StepsJson = "[" + string.Join(",", descriptions.Select(
                d => $$"""{"description":"{{d}}","expectedResult":"ok"}""")) + "]",
            CreatedByName = "tester",
        };
        _db.Set<TestStepTemplate>().Add(set);
        _db.SaveChanges();

        _db.Set<TestPlanStep>().Add(new TestPlanStep
        {
            TestPlanId = plan.Id,
            Position = position,
            TestStepTemplateId = set.Id,
        });
        _db.SaveChanges();
        return set;
    }

    private static IReadOnlyList<string> Descriptions(TestRunDto? run) =>
        [.. (run?.Steps ?? []).Select(s => s.Description)];

    // ---- starting ----------------------------------------------------------------------------

    [Fact]
    public async Task Starting_a_run_copies_the_plans_steps_in_order()
    {
        var plan = AddPlan();
        AddStep(plan, 0, "Open the app");
        AddStep(plan, 1, "Sign in");

        var run = await NewService().StartAsync(plan.Id, "tester");

        Assert.Equal(["Open the app", "Sign in"], Descriptions(run));
    }

    [Fact]
    public async Task Every_copied_step_starts_pending()
    {
        var plan = AddPlan();
        AddStep(plan, 0, "Open the app");

        var run = await NewService().StartAsync(plan.Id, "tester");

        Assert.All(run!.Steps!, s => Assert.Equal("pending", s.Status));
    }

    /// <summary>
    /// The reason a run copies rather than references. An edit to the plan is a change to how the
    /// procedure will be run NEXT time, not a rewrite of what somebody already did.
    /// </summary>
    [Fact]
    public async Task Editing_the_plan_afterwards_does_not_change_a_run_already_started()
    {
        var plan = AddPlan();
        var step = AddStep(plan, 0, "Original wording");
        var svc = NewService();
        var run = await svc.StartAsync(plan.Id, "tester");

        step.Description = "Rewritten later";
        _db.SaveChanges();

        Assert.Equal(["Original wording"], Descriptions(await svc.GetDtoAsync(run!.Id)));
    }

    [Fact]
    public async Task Deleting_a_plan_step_afterwards_does_not_shrink_a_run_already_started()
    {
        var plan = AddPlan();
        var step = AddStep(plan, 0, "Open the app");
        var svc = NewService();
        var run = await svc.StartAsync(plan.Id, "tester");

        _db.Set<TestPlanStep>().Remove(step);
        _db.SaveChanges();

        Assert.Single(Descriptions(await svc.GetDtoAsync(run!.Id)));
    }

    /// <summary>
    /// A reference entry is one row in the plan and several steps in the run: the set is expanded
    /// as the run starts, so a set edited between two runs gives them different procedures, and
    /// each keeps its own.
    /// </summary>
    [Fact]
    public async Task A_referenced_step_set_is_expanded_into_the_run()
    {
        var plan = AddPlan();
        AddSetReference(plan, 0, "Open the login page", "Enter credentials");
        AddStep(plan, 1, "Check the dashboard");

        var run = await NewService().StartAsync(plan.Id, "tester");

        Assert.Equal(
            ["Open the login page", "Enter credentials", "Check the dashboard"],
            Descriptions(run));
    }

    [Fact]
    public async Task Editing_a_step_set_reaches_the_next_run_but_not_the_last_one()
    {
        var plan = AddPlan();
        var set = AddSetReference(plan, 0, "Old way");
        var svc = NewService();
        var before = await svc.StartAsync(plan.Id, "tester");

        set.StepsJson = """[{"description":"New way","expectedResult":"ok"}]""";
        _db.SaveChanges();
        var after = await svc.StartAsync(plan.Id, "tester");

        Assert.Equal(["Old way"], Descriptions(await svc.GetDtoAsync(before!.Id)));
        Assert.Equal(["New way"], Descriptions(after));
    }

    /// <summary>
    /// A deleted set leaves an entry pointing at nothing. Skipping it keeps the run startable;
    /// the alternative is a plan that can no longer be executed at all.
    /// </summary>
    [Fact]
    public async Task An_entry_whose_step_set_was_deleted_is_skipped()
    {
        var plan = AddPlan();
        var set = AddSetReference(plan, 0, "From the set");
        AddStep(plan, 1, "Inline step");

        _db.Set<TestStepTemplate>().Remove(set);
        _db.SaveChanges();

        Assert.Equal(["Inline step"], Descriptions(await NewService().StartAsync(plan.Id, "tester")));
    }

    [Fact]
    public async Task A_plan_with_no_steps_still_starts()
    {
        var run = await NewService().StartAsync(AddPlan().Id, "tester");

        Assert.NotNull(run);
        Assert.Empty(run.Steps!);
    }

    [Fact]
    public async Task Starting_a_run_of_a_plan_that_does_not_exist_reports_nothing()
        => Assert.Null(await NewService().StartAsync(9999, "tester"));

    /// <summary>
    /// Run numbers are the per-project "RUN-{n}" a person cites, so they must not repeat.
    /// </summary>
    [Fact]
    public async Task Runs_are_numbered_in_sequence_within_a_project()
    {
        var plan = AddPlan();
        var svc = NewService();

        var first = await svc.StartAsync(plan.Id, "tester");
        var second = await svc.StartAsync(plan.Id, "tester");

        Assert.Equal("RUN-1", first!.RefCode);
        Assert.Equal("RUN-2", second!.RefCode);
    }

    /// <summary>
    /// The plan is soft-deleted rather than removed, and the run stays meaningful without it: it
    /// still records what was executed and what the outcome was.
    /// </summary>
    [Fact]
    public async Task A_run_survives_the_deletion_of_its_plan()
    {
        var plan = AddPlan();
        AddStep(plan, 0, "Open the app");
        var svc = NewService();
        var run = await svc.StartAsync(plan.Id, "tester");

        await NewPlanService().DeleteAsync(plan.Id);

        var after = await svc.GetDtoAsync(run!.Id);
        Assert.NotNull(after);
        Assert.Equal(["Open the app"], Descriptions(after));
        Assert.Equal("(deleted test plan)", after.PlanTitle);
    }

    // ---- finishing ---------------------------------------------------------------------------

    [Fact]
    public async Task A_new_run_is_in_progress_and_carries_no_finish_time()
    {
        var run = await NewService().StartAsync(AddPlan().Id, "tester");

        Assert.Equal("in-progress", run!.Status);
        Assert.Null(run.CompletedAt);
    }

    [Fact]
    public async Task Finishing_a_run_stamps_the_time_it_finished()
    {
        var svc = NewService();
        var run = await svc.StartAsync(AddPlan().Id, "tester");

        var finished = await svc.UpdateAsync(run!.Id, new UpdateTestRunDto { Status = "passed" });

        Assert.Equal("passed", finished!.Status);
        Assert.NotNull(finished.CompletedAt);
    }

    /// <summary>
    /// Reopening clears the stamp. A live run that still reported a finish time would read as a
    /// completed result while its outcome was being changed.
    /// </summary>
    [Fact]
    public async Task Reopening_a_run_clears_its_finish_time()
    {
        var svc = NewService();
        var run = await svc.StartAsync(AddPlan().Id, "tester");
        await svc.UpdateAsync(run!.Id, new UpdateTestRunDto { Status = "failed" });

        var reopened = await svc.UpdateAsync(run.Id, new UpdateTestRunDto { Status = "in-progress" });

        Assert.Null(reopened!.CompletedAt);
    }

    /// <summary>
    /// Correcting the outcome of a finished run is not finishing it again, so the original time
    /// stands.
    /// </summary>
    [Fact]
    public async Task Changing_the_outcome_of_a_finished_run_keeps_the_original_finish_time()
    {
        var svc = NewService();
        var run = await svc.StartAsync(AddPlan().Id, "tester");
        var first = await svc.UpdateAsync(run!.Id, new UpdateTestRunDto { Status = "failed" });

        var corrected = await svc.UpdateAsync(run.Id, new UpdateTestRunDto { Status = "passed" });

        Assert.Equal(first!.CompletedAt, corrected!.CompletedAt);
    }

    /// <summary>
    /// Status is freeform so new workflows need no migration, which makes casing the one thing
    /// that has to be normalized: "Passed" and "passed" must not be two outcomes.
    /// </summary>
    [Fact]
    public async Task A_status_is_normalized_to_lower_case_and_trimmed()
    {
        var svc = NewService();
        var run = await svc.StartAsync(AddPlan().Id, "tester");

        var updated = await svc.UpdateAsync(run!.Id, new UpdateTestRunDto { Status = "  PASSED  " });

        Assert.Equal("passed", updated!.Status);
    }

    /// <summary>
    /// Saving notes alone must not reset the outcome, so a blank status means "unchanged" rather
    /// than "clear it".
    /// </summary>
    [Fact]
    public async Task An_omitted_status_leaves_the_current_one_alone()
    {
        var svc = NewService();
        var run = await svc.StartAsync(AddPlan().Id, "tester");
        await svc.UpdateAsync(run!.Id, new UpdateTestRunDto { Status = "passed" });

        var noted = await svc.UpdateAsync(run.Id, new UpdateTestRunDto { Status = "", Notes = "Retested" });

        Assert.Equal("passed", noted!.Status);
        Assert.Equal("Retested", noted.Notes);
    }

    /// <summary>
    /// What the controller gates step edits on: a finished run is closed for editing.
    /// </summary>
    [Fact]
    public async Task A_run_counts_as_completed_only_once_it_leaves_in_progress()
    {
        var svc = NewService();
        var run = await svc.StartAsync(AddPlan().Id, "tester");

        Assert.False(await svc.IsCompletedAsync(run!.Id));
        await svc.UpdateAsync(run.Id, new UpdateTestRunDto { Status = "passed" });
        Assert.True(await svc.IsCompletedAsync(run.Id));
    }

    [Fact]
    public async Task Updating_a_run_that_does_not_exist_reports_nothing()
        => Assert.Null(await NewService().UpdateAsync(9999, new UpdateTestRunDto { Status = "passed" }));
}
