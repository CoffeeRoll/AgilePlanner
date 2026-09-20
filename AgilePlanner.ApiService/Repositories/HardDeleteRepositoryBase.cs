using AgilePlanner.DataAccess.PlannerContext.Data;
using Microsoft.EntityFrameworkCore;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Repositories
{
    /// <summary>
    /// CRUD for entities that are really deleted, and that carry no audit trail.
    /// </summary>
    /// <remarks>
    /// The counterpart to <see cref="RepositoryBase{T}"/>, which soft-deletes and is constrained to
    /// <c>AuditableEntity</c>. Sixteen of twenty-two repositories hand-rolled these five methods
    /// (Specs/CodeQualityReview.md C1), and the reason the obvious ones could not simply move onto
    /// the existing base is that their entities are not auditable at all: <c>BoardColumn</c>,
    /// <c>Swimlane</c>, <c>LinkType</c> and <c>WorkflowState</c> are plain classes with an
    /// <c>Id</c>, so <c>RepositoryBase</c> would not even compile for them.
    /// <para>
    /// <b>The name is doing a job.</b> These two bases differ in the one way that is invisible at
    /// the call site and expensive to get wrong: pick this one for a soft-delete entity and deleted
    /// rows come back; pick the other for a hard-delete entity and rows never leave, quietly
    /// holding their unique keys against the next row that wants them. Spelling the choice out in
    /// the base class name means it is made deliberately, in the one line that declares it.
    /// </para>
    /// <para>
    /// Every repository moved onto this base hard-deleted already, so this preserves what each of
    /// them did rather than unifying them onto a new behaviour.
    /// </para>
    /// </remarks>
    public abstract class HardDeleteRepositoryBase<T>(ApplicationDbContext context) where T : class
    {
        protected readonly ApplicationDbContext _context = context;
        protected readonly DbSet<T> _dbSet = context.Set<T>();

        /// <summary>
        /// The entity with this key, or null.
        /// </summary>
        /// <remarks>
        /// <c>EF.Property</c> rather than a generic constraint carrying an <c>Id</c>: these
        /// entities share no base class or interface, and adding one purely to satisfy this would
        /// change the data model to suit the repository layer. It is also the form that always
        /// translates - a constraint-based <c>e.Id</c> relies on the provider resolving an
        /// interface member to a mapped column, which is exactly the kind of thing that works on
        /// the in-memory provider used by tests and fails against Postgres.
        /// <para>
        /// The key name is pinned by <c>RepositoryBaseTests</c>, so the string cannot rot silently.
        /// </para>
        /// </remarks>
        public virtual Task<T?> GetByIdAsync(long id) =>
            _dbSet.FirstOrDefaultAsync(e => EF.Property<long>(e, "Id") == id);

        public virtual async Task<IReadOnlyList<T>> GetAllAsync() => await _dbSet.ToListAsync();

        public virtual async Task<T> AddAsync(T entity)
        {
            var added = await _dbSet.AddAsync(entity);
            await _context.SaveChangesAsync();
            return added.Entity;
        }

        public virtual async Task<T> UpdateAsync(T entity)
        {
            _dbSet.Update(entity);
            await _context.SaveChangesAsync();
            return entity;
        }

        /// <summary>
        /// Removes the row. Returns false when there was nothing to remove.
        /// </summary>
        /// <remarks>
        /// Override to refuse a delete on a condition - <c>LinkTypeRepository</c> does, to protect
        /// the built-in link types - rather than checking at the call site, so the rule holds for
        /// every caller.
        /// </remarks>
        public virtual async Task<bool> DeleteAsync(long id)
        {
            var entity = await GetByIdAsync(id);
            if (entity is null)
            {
                return false;
            }

            _dbSet.Remove(entity);
            return await _context.SaveChangesAsync() > 0;
        }
    }
}
