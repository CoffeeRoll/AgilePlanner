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

        public async Task<IReadOnlyList<CardTypeDefinition>> GetAllAsync() => await _dbSet.ToListAsync();

        public async Task<IReadOnlyList<HierarchyLevel>> GetLevelsAsync()
            => await _context.Set<HierarchyLevel>().OrderBy(l => l.Rank).ToListAsync();

        public async Task<IReadOnlyList<CardTypeAllowedChild>> GetAllowedChildrenAsync()
            => await _context.Set<CardTypeAllowedChild>().ToListAsync();

        public async Task<IReadOnlyList<ProjectHiddenCardType>> GetHiddenAsync(IReadOnlyCollection<long> projectIds)
            => await _context.Set<ProjectHiddenCardType>().Where(h => projectIds.Contains(h.ProjectId)).ToListAsync();

        public async Task SetHiddenAsync(long projectId, long cardTypeId, bool hidden)
        {
            var set = _context.Set<ProjectHiddenCardType>();
            var row = await set.FirstOrDefaultAsync(h => h.ProjectId == projectId && h.CardTypeId == cardTypeId);
            if (hidden && row is null)
            {
                await set.AddAsync(new ProjectHiddenCardType { ProjectId = projectId, CardTypeId = cardTypeId });
            }
            else if (!hidden && row is not null)
            {
                set.Remove(row);
            }
            await _context.SaveChangesAsync();
        }

        public async Task ReplaceAllowedChildrenAsync(long parentTypeId, IReadOnlyCollection<long> childTypeIds)
        {
            var set = _context.Set<CardTypeAllowedChild>();
            set.RemoveRange(await set.Where(a => a.ParentTypeId == parentTypeId).ToListAsync());
            await set.AddRangeAsync(childTypeIds.Distinct()
                .Select(id => new CardTypeAllowedChild { ParentTypeId = parentTypeId, ChildTypeId = id }));
            await _context.SaveChangesAsync();
        }

        public async Task<HierarchyLevel> AddLevelAsync(HierarchyLevel level)
        {
            await _context.Set<HierarchyLevel>().AddAsync(level);
            await _context.SaveChangesAsync();
            return level;
        }

        public async Task SaveLevelsAsync(IReadOnlyList<HierarchyLevel> levels)
        {
            foreach (var level in levels)
            {
                _context.Set<HierarchyLevel>().Update(level);
                await _context.SaveChangesAsync();
            }
        }

        public async Task RemoveLevelAsync(HierarchyLevel level)
        {
            _context.Set<HierarchyLevel>().Remove(level);
            await _context.SaveChangesAsync();
        }

        public async Task<bool> AnyTypeOnLevelAsync(long levelId) => await _dbSet.AnyAsync(t => t.LevelId == levelId);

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
