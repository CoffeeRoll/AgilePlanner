using AgilePlanner.DataAccess.PlannerContext.Data;
using AgilePlanner.DataAccess.PlannerContext.Entities.Account;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Repositories
{
    public class UserRepository(ApplicationDbContext context)
    {
        private readonly ApplicationDbContext _context = context;
        private readonly DbSet<User> _dbSet = context.Set<User>();

        public async Task<User?> GetByIdAsync(Guid id)
        {
            return await _dbSet
                .Include(u => u.Projects)
                .FirstOrDefaultAsync(u => u.Id == id);
        }

        public async Task<User?> GetByIdentityProviderIdAsync(string identityProviderId)
        {
            return await _dbSet
                .Include(u => u.Projects)
                .FirstOrDefaultAsync(u => u.IdentityProviderId == identityProviderId);
        }

        public async Task<IReadOnlyList<User>> GetAllAsync()
        {
            return await _dbSet.Include(u => u.Projects).ToListAsync();
        }

        /// <summary>Typeahead search by name, username, or email — capped, so user dropdowns
        /// never pull the whole user table.</summary>
        public async Task<IReadOnlyList<User>> SearchAsync(string term, int limit)
        {
            var t = term.Trim().ToLower();
            var query = _dbSet.AsQueryable();
            if (t.Length > 0)
            {
                query = query.Where(u =>
                    u.Username.ToLower().Contains(t)
                    || u.Email.ToLower().Contains(t)
                    || (u.FirstName != null && u.FirstName.ToLower().Contains(t))
                    || (u.LastName != null && u.LastName.ToLower().Contains(t)));
            }
            return await query
                .OrderBy(u => u.Username)
                .Take(limit)
                .Include(u => u.Projects)
                .ToListAsync();
        }

        public async Task<User> AddAsync(User entity)
        {
            var added = await _dbSet.AddAsync(entity);
            await _context.SaveChangesAsync();
            return added.Entity;
        }

        public async Task<User> UpdateAsync(User entity)
        {
            _dbSet.Update(entity);
            await _context.SaveChangesAsync();
            return entity;
        }

        public async Task<bool> DeleteAsync(Guid id)
        {
            var entity = await _dbSet.FirstOrDefaultAsync(u => u.Id == id);
            if (entity == null)
            {
                return false;
            }

            _dbSet.Remove(entity);
            return await _context.SaveChangesAsync() > 0;
        }
    }
}
