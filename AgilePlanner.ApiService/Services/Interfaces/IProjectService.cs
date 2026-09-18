using AgilePlanner.Dtos.Planner;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Services.Interfaces
{
    public interface IProjectService
    {
        Task<ProjectDto> AddAsync(CreateProjectDto dto, string createdBy);

        /// <summary>
        /// What key a requested key (or a name) would actually get, before anything is created.
        /// </summary>
        /// <remarks>
        /// The create path has always resolved a collision by appending a number and saying
        /// nothing. This answers the same question early, so the dialog can.
        /// </remarks>
        /// <param name="excludeProjectId">The project being edited, whose own key is not a
        /// collision with itself.</param>
        Task<ProjectKeyCheckDto> CheckKeyAsync(string? requested, string? name, long? excludeProjectId = null);
        Task<bool> DeleteAsync(long id);
        Task<IReadOnlyList<ProjectDto>> GetByIdsAsync(IReadOnlyCollection<long> ids);
        Task<ProjectDto?> GetDtoAsync(long id);
        Task<IReadOnlyList<long>> PublicProjectIdsAsync();
        Task<ProjectDto?> UpdateAsync(long id, UpdateProjectDto dto);

        /// <summary>
        /// Projects this user has starred, newest first.
        /// </summary>
        Task<IReadOnlyList<long>> FavoriteProjectIdsAsync(Guid userId);

        /// <summary>
        /// Stars or unstars a project for this user. Idempotent either way.
        /// </summary>
        Task SetFavoriteAsync(long projectId, Guid userId, bool favorite);
    }
}