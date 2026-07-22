using AgilePlanner.Dtos.Planner;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Services.Interfaces
{
    public interface IProjectService
    {
        Task<ProjectDto> AddAsync(CreateProjectDto dto, string createdBy);
        Task<bool> DeleteAsync(long id);
        Task<IReadOnlyList<ProjectDto>> GetByIdsAsync(IReadOnlyCollection<long> ids);
        Task<ProjectDto?> GetDtoAsync(long id);
        Task<IReadOnlyList<long>> PublicProjectIdsAsync();
        Task<ProjectDto?> UpdateAsync(long id, UpdateProjectDto dto);

        /// <summary>Projects this user has starred, newest first.</summary>
        Task<IReadOnlyList<long>> FavoriteProjectIdsAsync(Guid userId);

        /// <summary>Stars or unstars a project for this user. Idempotent either way.</summary>
        Task SetFavoriteAsync(long projectId, Guid userId, bool favorite);
    }
}