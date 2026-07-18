using AgilePlanner.ApiService.Repositories.Interfaces;
using AgilePlanner.DataAccess.PlannerContext.Data;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using Microsoft.EntityFrameworkCore;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Repositories
{
    public class SprintScopeEventRepository(ApplicationDbContext _context) : ISprintScopeEventRepository
    {
        public async Task AddAsync(SprintScopeEvent scopeEvent)
        {
            _context.SprintScopeEvents.Add(scopeEvent);
            await _context.SaveChangesAsync();
        }

        public async Task<IReadOnlyList<SprintScopeEvent>> GetBySprintAsync(long sprintId)
        {
            return await _context.SprintScopeEvents
                .Where(e => e.SprintId == sprintId)
                .OrderBy(e => e.OccurredAt)
                .ThenBy(e => e.Id)
                .ToListAsync();
        }
    }
}
