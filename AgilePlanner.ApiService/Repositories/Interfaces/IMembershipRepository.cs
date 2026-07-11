using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Repositories.Interfaces
{
    public interface IMembershipRepository
    {
        Task<int> CountAdminsAsync(long projectId);
        Task<ProjectMember> AddAsync(ProjectMember member);
        Task<ProjectMember?> GetAsync(long projectId, Guid userId);
        Task<IReadOnlyList<ProjectMember>> GetByProjectAsync(long projectId);
        Task<IReadOnlyList<long>> GetProjectIdsForUserAsync(Guid userId);
        Task<ProjectMember> UpdateAsync(ProjectMember member);
        Task<bool> RemoveAsync(long projectId, Guid userId);
    }
}