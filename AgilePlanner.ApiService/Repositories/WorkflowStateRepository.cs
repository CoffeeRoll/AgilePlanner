using AgilePlanner.ApiService.Repositories.Interfaces;
using AgilePlanner.DataAccess.PlannerContext.Data;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using Microsoft.EntityFrameworkCore;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Repositories
{
    public class WorkflowStateRepository(ApplicationDbContext context) : IWorkflowStateRepository
    {
        private readonly ApplicationDbContext _context = context;
        private readonly DbSet<WorkflowState> _dbSet = context.Set<WorkflowState>();

        public async Task<IReadOnlyList<WorkflowState>> GetForWorkflowAsync(long projectId, long cardTypeId)
            => await _dbSet
                .Where(s => s.ProjectId == projectId && s.CardTypeId == cardTypeId)
                .OrderBy(s => s.Position)
                .ThenBy(s => s.Id)
                .ToListAsync();

        public async Task<WorkflowState?> GetByIdAsync(long id)
            => await _dbSet.FirstOrDefaultAsync(s => s.Id == id);

        public async Task AddRangeAsync(IEnumerable<WorkflowState> states)
        {
            await _dbSet.AddRangeAsync(states);
            await _context.SaveChangesAsync();
        }

        public async Task<WorkflowState> AddAsync(WorkflowState state)
        {
            await _dbSet.AddAsync(state);
            await _context.SaveChangesAsync();
            return state;
        }

        public async Task RemoveAsync(WorkflowState state)
        {
            _dbSet.Remove(state);
            await _context.SaveChangesAsync();
        }
    }
}
