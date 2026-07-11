using AgilePlanner.ApiService.Repositories.Interfaces;
using AgilePlanner.DataAccess.PlannerContext.Data;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using Microsoft.EntityFrameworkCore;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Repositories
{
    public class SwimlaneRepository(ApplicationDbContext context) : ISwimlaneRepository
    {
        private readonly ApplicationDbContext _context = context;
        private readonly DbSet<Swimlane> _dbSet = context.Set<Swimlane>();

        public async Task<Swimlane?> GetByIdAsync(long id)
        {
            return await _dbSet.FirstOrDefaultAsync(s => s.Id == id);
        }

        public async Task<IReadOnlyList<Swimlane>> GetByBoardAsync(long boardId)
        {
            return await _dbSet
                .Where(s => s.BoardId == boardId)
                .OrderBy(s => s.Position)
                .ToListAsync();
        }

        public async Task<Swimlane> AddAsync(Swimlane entity)
        {
            var added = await _dbSet.AddAsync(entity);
            await _context.SaveChangesAsync();
            return added.Entity;
        }

        public async Task<Swimlane> UpdateAsync(Swimlane entity)
        {
            _dbSet.Update(entity);
            await _context.SaveChangesAsync();
            return entity;
        }

        public async Task<bool> DeleteAsync(long id)
        {
            var entity = await GetByIdAsync(id);
            if (entity == null)
            {
                return false;
            }

            _dbSet.Remove(entity);
            return await _context.SaveChangesAsync() > 0;
        }
    }
}
