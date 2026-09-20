using AgilePlanner.ApiService.Repositories.Interfaces;
using AgilePlanner.DataAccess.PlannerContext.Data;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using Microsoft.EntityFrameworkCore;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Repositories
{
    public class LinkTypeRepository(ApplicationDbContext context)
        : HardDeleteRepositoryBase<LinkType>(context), ILinkTypeRepository
    {
        /// <summary>
        /// Built-in types first, then the project's own, each group by id.
        /// </summary>
        /// <remarks>
        /// Overrides the base's unordered <c>GetAllAsync</c>: this list is rendered as a picker, so
        /// the familiar types belong at the top where they are reached without reading.
        /// </remarks>
        public override async Task<IReadOnlyList<LinkType>> GetAllAsync()
        {
            return await _dbSet
                .OrderByDescending(t => t.IsBuiltIn)
                .ThenBy(t => t.Id)
                .ToListAsync();
        }

        /// <summary>
        /// Removes a link type, refusing the built-in ones.
        /// </summary>
        /// <remarks>
        /// The guard lives here rather than at the call site so it holds for every caller. The
        /// built-ins are referenced by the seeded data and by card links created against them;
        /// removing one would leave those links pointing at nothing, and it is not a thing any
        /// project should be able to do to itself.
        /// </remarks>
        public override async Task<bool> DeleteAsync(long id)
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
