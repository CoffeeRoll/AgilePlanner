using AgilePlanner.DataAccess.PlannerContext.Entities.Account;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Repositories.Interfaces
{
    public interface IUserRepository
    {
        Task<User> AddAsync(User entity);
        Task<bool> DeleteAsync(Guid id);
        Task<IReadOnlyList<User>> GetAllAsync();
        Task<User?> GetByIdAsync(Guid id);
        Task<IReadOnlyList<User>> GetByIdsAsync(IReadOnlyCollection<Guid> ids);
        Task<User?> GetByIdentityProviderIdAsync(string identityProviderId);
        Task<User?> GetByUsernameOrEmailAsync(string usernameOrEmail);
        Task<IReadOnlyList<User>> SearchAsync(string term, int limit);
        Task<User> UpdateAsync(User entity);
    }
}