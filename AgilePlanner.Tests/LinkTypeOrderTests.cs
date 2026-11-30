using AgilePlanner.ApiService.Repositories;
using AgilePlanner.ApiService.Services;
using AgilePlanner.DataAccess.PlannerContext.Data;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using AgilePlanner.Dtos.Planner;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace AgilePlanner.Tests;

/// <summary>
/// Which link types mean "the source finishes first". The dependency graph checks only those
/// links against the plan, so a type that sets an order by mistake turns ordinary links into
/// problems, and one that cannot set an order hides real ones.
/// </summary>
public class LinkTypeOrderTests : IDisposable
{
    private readonly ApplicationDbContext _db = InMemoryDb.NewContext(Guid.NewGuid().ToString());

    public void Dispose() => _db.Dispose();

    private LinkTypeService NewService() => new(
        new LinkTypeRepository(_db), NullLogger<LinkTypeService>.Instance, TestMapper.Instance);

    private LinkType Add(long id, string forward, string reverse, bool setsOrder = false)
    {
        var type = new LinkType { Id = id, ForwardLabel = forward, ReverseLabel = reverse, SetsOrder = setsOrder };
        _db.Set<LinkType>().Add(type);
        _db.SaveChanges();
        return type;
    }

    [Theory]
    [InlineData("Relates to", "Relates to", true)]
    [InlineData("Relates to", " Relates to ", true)]
    [InlineData("Relates to", "", true)]
    [InlineData("Blocks", "Is blocked by", false)]
    [InlineData("Blocks", "blocks", false)]
    public void A_type_that_reads_the_same_both_ways_is_symmetric(string forward, string reverse, bool symmetric)
        => Assert.Equal(symmetric, LinkTypeService.IsSymmetric(forward, reverse));

    [Fact]
    public async Task A_new_type_keeps_the_order_it_was_made_with()
    {
        var created = await NewService().AddAsync(new CreateLinkTypeDto
        {
            ForwardLabel = "Is needed by",
            ReverseLabel = "Depends on",
            SetsOrder = true,
        });

        Assert.True(created.SetsOrder);
        Assert.Equal(new HashSet<long> { created.Id }, await NewService().GetOrderTypeIdsAsync());
    }

    [Fact]
    public async Task An_order_can_be_turned_on_and_off()
    {
        var type = Add(7, "Feeds", "Is fed by");

        var on = await NewService().UpdateAsync(type.Id, new UpdateLinkTypeDto { SetsOrder = true });
        Assert.True(on!.SetsOrder);
        Assert.True((await _db.Set<LinkType>().AsNoTracking().SingleAsync(t => t.Id == 7, TestContext.Current.CancellationToken)).SetsOrder);

        var off = await NewService().UpdateAsync(type.Id, new UpdateLinkTypeDto { SetsOrder = false });
        Assert.False(off!.SetsOrder);
    }

    [Fact]
    public async Task A_symmetric_type_is_never_given_an_order()
    {
        // The controller refuses this with a coded error; the service holds the rule too, so no
        // other caller can store an order on a type with no direction.
        var type = Add(8, "Relates to", "Relates to");

        var result = await NewService().UpdateAsync(type.Id, new UpdateLinkTypeDto { SetsOrder = true });

        Assert.False(result!.SetsOrder);
        Assert.Empty(await NewService().GetOrderTypeIdsAsync());
    }

    [Fact]
    public async Task Changing_a_type_that_does_not_exist_finds_nothing()
        => Assert.Null(await NewService().UpdateAsync(404, new UpdateLinkTypeDto { SetsOrder = true }));
}
