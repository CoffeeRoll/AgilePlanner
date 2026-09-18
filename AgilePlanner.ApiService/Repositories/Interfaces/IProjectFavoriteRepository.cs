using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Repositories.Interfaces
{
    /// <summary>
    /// Per-user project stars. See ProjectFavorite.
    /// </summary>
    public interface IProjectFavoriteRepository
    {
        /// <summary>
        /// Projects this user has starred, newest first.
        /// </summary>
        Task<IReadOnlyList<long>> GetProjectIdsForUserAsync(Guid userId);

        /// <summary>
        /// Users who starred this project.
        /// </summary>
        Task<IReadOnlyList<Guid>> GetUserIdsForProjectAsync(long projectId);

        /// <summary>
        /// Stars the project. Idempotent - re-starring keeps the original date.
        /// </summary>
        Task AddAsync(long projectId, Guid userId);

        Task RemoveAsync(long projectId, Guid userId);

        /// <summary>
        /// Drops this project's stars for the given users (visibility pruning).
        /// </summary>
        Task RemoveForUsersAsync(long projectId, IReadOnlyCollection<Guid> userIds);
    }
}
