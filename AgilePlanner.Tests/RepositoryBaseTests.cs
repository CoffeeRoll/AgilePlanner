using AgilePlanner.ApiService.Repositories;
using AgilePlanner.DataAccess.PlannerContext.Data;
using AgilePlanner.DataAccess.PlannerContext.Entities;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using Microsoft.EntityFrameworkCore;
using System.Reflection;

namespace AgilePlanner.Tests;

/// <summary>
/// The two repository bases, and the one difference between them that matters.
/// </summary>
/// <remarks>
/// Sixteen of twenty-two repositories hand-rolled the same five methods
/// (Specs/CodeQualityReview.md C1). Moving them onto a base is only safe because of a distinction
/// the review's recommendation did not survive contact with: four of the obvious candidates
/// (<c>BoardColumn</c>, <c>Swimlane</c>, <c>LinkType</c>, <c>WorkflowState</c>) are not
/// <c>AuditableEntity</c> at all and HARD delete, while <c>RepositoryBase</c> is soft-delete only.
/// Moving them onto it would have turned four hard deletes into soft ones - rows that never leave,
/// quietly holding their unique keys against the next row that wants them.
///
/// So the property under test is not "CRUD works". It is that each repository still deletes the
/// way it always did.
/// </remarks>
public class RepositoryBaseTests : IDisposable
{
    private readonly ApplicationDbContext _db = InMemoryDb.NewContext(Guid.NewGuid().ToString());

    public void Dispose() => _db.Dispose();

    // ---- hard delete really removes the row -----------------------------------------------------

    [Fact]
    public async Task Deleting_a_column_removes_the_row_rather_than_flagging_it()
    {
        var repo = new ColumnRepository(_db);
        var column = await repo.AddAsync(new BoardColumn { BoardId = 1, Name = "Doing", Position = 0 });

        Assert.True(await repo.DeleteAsync(column.Id));

        Assert.Empty(_db.Set<BoardColumn>());
        Assert.Null(await repo.GetByIdAsync(column.Id));
    }

    [Fact]
    public async Task Deleting_a_swimlane_removes_the_row_rather_than_flagging_it()
    {
        var repo = new SwimlaneRepository(_db);
        var lane = await repo.AddAsync(new Swimlane { BoardId = 1, Name = "Expedite", Position = 0 });

        Assert.True(await repo.DeleteAsync(lane.Id));

        Assert.Empty(_db.Set<Swimlane>());
    }

    [Fact]
    public async Task Deleting_something_that_is_not_there_reports_false()
        => Assert.False(await new ColumnRepository(_db).DeleteAsync(9999));

    // ---- soft delete still keeps the row --------------------------------------------------------

    /// <summary>
    /// The opposite guarantee, and the reason this one stayed on the other base. Step set numbers
    /// must never be reused, which only works while the deleted rows are still there to be counted.
    /// </summary>
    [Fact]
    public async Task Deleting_a_step_set_keeps_the_row_so_its_number_is_never_reused()
    {
        var repo = new TestStepTemplateRepository(_db);
        var set = await repo.AddAsync(new TestStepTemplate
        {
            ProjectId = 1,
            Number = 7,
            Name = "Log in as admin",
            CreatedByName = "tester",
        });

        Assert.True(await repo.DeleteAsync(set.Id));

        // Gone from every read path...
        Assert.Null(await repo.GetByIdAsync(set.Id));
        Assert.Empty(await repo.GetByProjectAsync(1));
        // ...but still on disk, still holding number 7.
        Assert.True(_db.Set<TestStepTemplate>().IgnoreQueryFilters().Any(t => t.Id == set.Id));
        Assert.Equal(7, await repo.GetMaxNumberAsync(1));
    }

    /// <summary>
    /// The same guarantee for requirements. Nothing else catches this repository moving onto the
    /// hard-delete base: the rest of the suite still passes. REQ numbers are user-facing references that
    /// people paste into tickets and documents, so reusing one silently repoints an old reference
    /// at unrelated work.
    /// </summary>
    [Fact]
    public async Task Deleting_a_requirement_keeps_the_row_so_its_number_is_never_reused()
    {
        var repo = new RequirementRepository(_db);
        var requirement = await repo.AddAsync(new Requirement
        {
            ProjectId = 1,
            Number = 12,
            Title = "Audit trail retention",
            CreatedByName = "tester",
        });

        Assert.True(await repo.DeleteAsync(requirement.Id));

        Assert.Null(await repo.GetByIdAsync(requirement.Id));
        Assert.Null(await repo.GetByNumberAsync(1, 12));
        Assert.Empty(await repo.GetByProjectAsync(1));
        Assert.True(_db.Set<Requirement>().IgnoreQueryFilters().Any(r => r.Id == requirement.Id));
        Assert.Equal(12, await repo.GetMaxNumberAsync(1));
    }

    // ---- an override that refuses ---------------------------------------------------------------

    [Fact]
    public async Task A_built_in_link_type_cannot_be_deleted()
    {
        var repo = new LinkTypeRepository(_db);
        var builtIn = await repo.AddAsync(new LinkType
        {
            ForwardLabel = "Blocks",
            ReverseLabel = "Is blocked by",
            IsBuiltIn = true,
        });

        Assert.False(await repo.DeleteAsync(builtIn.Id));
        Assert.Single(_db.Set<LinkType>());
    }

    [Fact]
    public async Task A_custom_link_type_can_be_deleted()
    {
        var repo = new LinkTypeRepository(_db);
        var custom = await repo.AddAsync(new LinkType
        {
            ForwardLabel = "Supersedes",
            ReverseLabel = "Superseded by",
            IsBuiltIn = false,
        });

        Assert.True(await repo.DeleteAsync(custom.Id));
        Assert.Empty(_db.Set<LinkType>());
    }

    /// <summary>
    /// The built-ins sort first because the list is rendered as a picker.
    /// </summary>
    [Fact]
    public async Task Link_types_list_built_ins_first()
    {
        var repo = new LinkTypeRepository(_db);
        await repo.AddAsync(new LinkType { ForwardLabel = "Custom", ReverseLabel = "Custom", IsBuiltIn = false });
        await repo.AddAsync(new LinkType { ForwardLabel = "Blocks", ReverseLabel = "Blocked by", IsBuiltIn = true });

        var all = await repo.GetAllAsync();

        Assert.True(all[0].IsBuiltIn);
        Assert.False(all[1].IsBuiltIn);
    }

    // ---- the rest of the inherited surface ------------------------------------------------------

    [Fact]
    public async Task Getting_by_id_finds_the_row_it_was_given()
    {
        var repo = new ColumnRepository(_db);
        var a = await repo.AddAsync(new BoardColumn { BoardId = 1, Name = "A", Position = 0 });
        var b = await repo.AddAsync(new BoardColumn { BoardId = 1, Name = "B", Position = 1 });

        Assert.Equal("A", (await repo.GetByIdAsync(a.Id))!.Name);
        Assert.Equal("B", (await repo.GetByIdAsync(b.Id))!.Name);
    }

    [Fact]
    public async Task Updating_persists_the_change()
    {
        var repo = new ColumnRepository(_db);
        var column = await repo.AddAsync(new BoardColumn { BoardId = 1, Name = "Doing", Position = 0 });

        column.Name = "In progress";
        await repo.UpdateAsync(column);

        Assert.Equal("In progress", (await repo.GetByIdAsync(column.Id))!.Name);
    }

    [Fact]
    public async Task Board_scoped_reads_are_scoped_to_the_board_and_ordered_by_position()
    {
        var repo = new ColumnRepository(_db);
        await repo.AddAsync(new BoardColumn { BoardId = 1, Name = "Second", Position = 1 });
        await repo.AddAsync(new BoardColumn { BoardId = 1, Name = "First", Position = 0 });
        await repo.AddAsync(new BoardColumn { BoardId = 2, Name = "Other board", Position = 0 });

        var columns = await repo.GetByBoardAsync(1);

        Assert.Equal(["First", "Second"], columns.Select(c => c.Name));
    }

    // ---- the string the base indexes by ---------------------------------------------------------

    /// <summary>
    /// <see cref="HardDeleteRepositoryBase{T}"/> looks the key up as <c>EF.Property&lt;long&gt;(e,
    /// "Id")</c>, because its entities share no base class or interface to constrain on. That is a
    /// string, and a renamed key would not fail to compile - it would throw at runtime, on a read
    /// path, in production.
    /// </summary>
    /// <remarks>
    /// Stated over the entity types rather than by querying, so it holds without a database and
    /// names the offender directly.
    /// </remarks>
    [Fact]
    public void Every_hard_delete_entity_really_has_a_long_Id()
    {
        var entities = typeof(HardDeleteRepositoryBase<>).Assembly.GetTypes()
            .Where(t => !t.IsAbstract && t.BaseType is { IsGenericType: true }
                        && t.BaseType.GetGenericTypeDefinition() == typeof(HardDeleteRepositoryBase<>))
            .Select(t => t.BaseType!.GetGenericArguments()[0])
            .Distinct()
            .ToList();

        // A guard that checks nothing passes by finding nothing.
        Assert.NotEmpty(entities);

        foreach (var entity in entities)
        {
            var id = entity.GetProperty("Id", BindingFlags.Public | BindingFlags.Instance);
            Assert.True(
                id is not null && id.PropertyType == typeof(long),
                $"{entity.Name} is used with HardDeleteRepositoryBase, which reads EF.Property<long>(e, \"Id\"), "
                    + "but it has no public long Id. That fails at runtime, not at compile time.");
        }
    }

    /// <summary>
    /// The other half of the same distinction: anything on the SOFT-delete base must actually
    /// carry the flag that base sets, or its "delete" writes nothing.
    /// </summary>
    [Fact]
    public void Every_soft_delete_entity_is_auditable()
    {
        var entities = typeof(RepositoryBase<>).Assembly.GetTypes()
            .Where(t => !t.IsAbstract && t.BaseType is { IsGenericType: true }
                        && t.BaseType.GetGenericTypeDefinition() == typeof(RepositoryBase<>))
            .Select(t => t.BaseType!.GetGenericArguments()[0])
            .Distinct()
            .ToList();

        Assert.NotEmpty(entities);
        Assert.All(entities, e => Assert.True(typeof(AuditableEntity).IsAssignableFrom(e)));
    }
}
