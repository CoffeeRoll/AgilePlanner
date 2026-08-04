using AgilePlanner.ApiService.Repositories.Interfaces;
using AgilePlanner.DataAccess.PlannerContext.Data;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using Microsoft.EntityFrameworkCore;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Repositories
{
    public class CardTypeDefinitionRepository(ApplicationDbContext context) : ICardTypeDefinitionRepository
    {
        private readonly ApplicationDbContext _context = context;
        private readonly DbSet<CardTypeDefinition> _dbSet = context.Set<CardTypeDefinition>();

        public async Task<IReadOnlyList<CardTypeDefinition>> GetCustomAsync()
            => await _dbSet.Where(t => t.ProjectId != null).ToListAsync();

        public async Task<CardTypeDefinition?> GetByIdAsync(long id)
            => await _dbSet.FirstOrDefaultAsync(t => t.Id == id);

        public async Task<CardTypeDefinition> AddAsync(CardTypeDefinition definition)
        {
            await _dbSet.AddAsync(definition);
            await _context.SaveChangesAsync();
            return definition;
        }

        public async Task<CardTypeDefinition> UpdateAsync(CardTypeDefinition definition)
        {
            _dbSet.Update(definition);
            await _context.SaveChangesAsync();
            return definition;
        }

        public async Task RemoveAsync(CardTypeDefinition definition)
        {
            _dbSet.Remove(definition);
            await _context.SaveChangesAsync();
        }
    }
}
