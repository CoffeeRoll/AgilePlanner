using AgilePlanner.ApiService.Repositories.Interfaces;
using AgilePlanner.DataAccess.PlannerContext.Data;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using Microsoft.EntityFrameworkCore;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Repositories
{
    public class LinkTypeRepository(ApplicationDbContext context) : ILinkTypeRepository
    {
        private readonly ApplicationDbContext _context = context;
        private readonly DbSet<LinkType> _dbSet = context.Set<LinkType>();

        public Task<LinkType?> GetByIdAsync(long id)
            => _dbSet.FirstOrDefaultAsync(t => t.Id == id);

        public async Task<IReadOnlyList<LinkType>> GetAllAsync()
        {
            return await _dbSet
                .OrderByDescending(t => t.IsBuiltIn)
                .ThenBy(t => t.Id)
                .ToListAsync();
        }

        public async Task<LinkType> AddAsync(LinkType type)
        {
            var added = await _dbSet.AddAsync(type);
            await _context.SaveChangesAsync();
            return added.Entity;
        }

        public async Task<bool> DeleteAsync(long id)
        {
            var type = await GetByIdAsync(id);
            if (type is null || type.IsBuiltIn)
            {
                return false;
            }
            _dbSet.Remove(type);
            return await _context.SaveChangesAsync() > 0;
        }
    }
}
