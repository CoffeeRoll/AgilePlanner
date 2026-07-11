using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using AgilePlanner.Dtos.Planner;
using System;
using System.Collections.Generic;
using System.Security.Claims;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Services.Interfaces
{
    public interface IProjectMemberService
    {
        Task<IReadOnlyList<long>> AccessibleProjectIdsAsync(Guid userId);
        Task<ProjectMemberDto?> AddAsync(long projectId, AddProjectMemberDto dto);
        Task<bool> CanAccessAsync(long projectId, ClaimsPrincipal? principal);
        Task<bool> CanEditAsync(long projectId, ClaimsPrincipal? principal);
        Task EnsureCreatorAdminAsync(long projectId, Guid userId);
        Task<ProjectRole?> GetRoleAsync(long projectId, Guid userId);
        Task<bool> IsAdminAsync(long projectId, ClaimsPrincipal? principal);
        Task<IReadOnlyList<ProjectMemberDto>> ListAsync(long projectId);
        Task<bool> RemoveAsync(long projectId, Guid userId);
        Task<Guid?> ResolveUserIdAsync(ClaimsPrincipal? principal);
        Task<bool> UpdateRoleAsync(long projectId, Guid userId, int role);
    }
}