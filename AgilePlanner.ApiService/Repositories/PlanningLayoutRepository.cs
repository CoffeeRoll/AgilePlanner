using AgilePlanner.ApiService.Repositories.Interfaces;
using AgilePlanner.DataAccess.PlannerContext.Data;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Repositories;

/// <summary>
/// Saved planning-page layouts. Hard delete: a layout is a preference, and a deleted one is gone.
/// </summary>
public class PlanningLayoutRepository(ApplicationDbContext context) : IPlanningLayoutRepository
{
    private readonly DbSet<PlanningLayout> _layouts = context.PlanningLayouts;

    public Task<PlanningLayout?> GetAsync(long id) =>
        _layouts.Include(l => l.Columns).FirstOrDefaultAsync(l => l.Id == id);

    public async Task<IReadOnlyList<PlanningLayout>> GetVisibleAsync(Guid userId, long projectId) =>
        await _layouts.AsNoTracking()
            .Include(l => l.Columns)
            .Where(l => (l.ProjectId == null && l.OwnerUserId == userId) || l.ProjectId == projectId)
            .OrderBy(l => l.ProjectId == null ? 0 : 1)
            .ThenBy(l => l.SortOrder)
            .ThenBy(l => l.Id)
            .ToListAsync();

    public Task<int> CountPersonalAsync(Guid userId) =>
        _layouts.CountAsync(l => l.ProjectId == null && l.OwnerUserId == userId);

    public Task<int> CountSharedAsync(long projectId) =>
        _layouts.CountAsync(l => l.ProjectId == projectId);

    public async Task<PlanningLayout> AddAsync(PlanningLayout layout)
    {
        _layouts.Add(layout);
        await context.SaveChangesAsync();
        return layout;
    }

    public Task SaveAsync() => context.SaveChangesAsync();

    public async Task DeleteAsync(PlanningLayout layout)
    {
        _layouts.Remove(layout);
        await context.SaveChangesAsync();
    }
}
