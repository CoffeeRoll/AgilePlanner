using AgilePlanner.ApiService.Repositories.Interfaces;
using AgilePlanner.DataAccess.PlannerContext.Data;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using Microsoft.EntityFrameworkCore;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Repositories
{
    public class ColumnRepository(ApplicationDbContext context) : IColumnRepository
    {
        private readonly ApplicationDbContext _context = context;
        private readonly DbSet<BoardColumn> _dbSet = context.Set<BoardColumn>();

        public async Task<BoardColumn?> GetByIdAsync(long id)
        {
            return await _dbSet.FirstOrDefaultAsync(c => c.Id == id);
        }

        public async Task<IReadOnlyList<BoardColumn>> GetByBoardAsync(long boardId)
        {
            return await _dbSet
                .Where(c => c.BoardId == boardId)
                .OrderBy(c => c.Position)
                .ToListAsync();
        }

        public async Task<BoardColumn> AddAsync(BoardColumn entity)
        {
            var added = await _dbSet.AddAsync(entity);
            await _context.SaveChangesAsync();
            return added.Entity;
        }

        public async Task<BoardColumn> UpdateAsync(BoardColumn entity)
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
