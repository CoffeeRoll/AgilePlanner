using AgilePlanner.ApiService.Repositories;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using AgilePlanner.Dtos.Planner;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Services;

/// <summary>
/// Owns project membership and the access checks built on top of it. Members (and anyone,
/// for public projects) can view a project's data; only members can change it, and only
/// project admins can manage members or configure boards.
/// </summary>
public class ProjectMemberService(
    MembershipRepository _members,
    UserRepository _users,
    ProjectRepository _projects,
    ILogger<ProjectMemberService> _logger)
{
    /// <summary>
    /// Resolves the application user id for the signed-in principal. Tries the Keycloak
    /// subject id (the JWT 'sub', which some handlers remap to NameIdentifier) first, then
    /// falls back to matching the preferred_username/name against the seeded app users.
    /// </summary>
    public async Task<Guid?> ResolveUserIdAsync(ClaimsPrincipal? principal)
    {
        if (principal is null)
        {
            return null;
        }

        var idpId = principal.FindFirst("sub")?.Value
                    ?? principal.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        if (!string.IsNullOrEmpty(idpId))
        {
            var byId = await _users.GetByIdentityProviderIdAsync(idpId);
            if (byId is not null)
            {
                return byId.Id;
            }
        }

        var username = principal.FindFirst("preferred_username")?.Value
                       ?? principal.Identity?.Name;
        if (!string.IsNullOrEmpty(username))
        {
            var all = await _users.GetAllAsync();
            var match = all.FirstOrDefault(u =>
                string.Equals(u.Username, username, StringComparison.OrdinalIgnoreCase)
                || string.Equals(u.Email, username, StringComparison.OrdinalIgnoreCase));
            if (match is not null)
            {
                return match.Id;
            }
        }

        return null;
    }

    public async Task<ProjectRole?> GetRoleAsync(long projectId, Guid userId)
    {
        var member = await _members.GetAsync(projectId, userId);
        return member?.Role;
    }

    /// <summary>Read access: any member, or any signed-in user when the project is public.</summary>
    public async Task<bool> CanAccessAsync(long projectId, ClaimsPrincipal? principal)
    {
        var userId = await ResolveUserIdAsync(principal);
        if (userId is null)
        {
            return false;
        }
        if (await _members.GetAsync(projectId, userId.Value) is not null)
        {
            return true;
        }
        var project = await _projects.GetByIdAsync(projectId);
        return project?.IsPublic == true;
    }

    public async Task<bool> IsAdminAsync(long projectId, ClaimsPrincipal? principal)
    {
        var userId = await ResolveUserIdAsync(principal);
        if (userId is null)
        {
            return false;
        }
        var member = await _members.GetAsync(projectId, userId.Value);
        return member?.Role == ProjectRole.Admin;
    }

    /// <summary>Member or Admin — Observers see everything but cannot change anything.</summary>
    public async Task<bool> CanEditAsync(long projectId, ClaimsPrincipal? principal)
    {
        var userId = await ResolveUserIdAsync(principal);
        if (userId is null)
        {
            return false;
        }
        var member = await _members.GetAsync(projectId, userId.Value);
        return member is not null && member.Role != ProjectRole.Observer;
    }

    public async Task<IReadOnlyList<long>> AccessibleProjectIdsAsync(Guid userId)
        => await _members.GetProjectIdsForUserAsync(userId);

    /// <summary>Adds the project creator as its first admin.</summary>
    public async Task EnsureCreatorAdminAsync(long projectId, Guid userId)
    {
        if (await _members.GetAsync(projectId, userId) is null)
        {
            await _members.AddAsync(new ProjectMember { ProjectId = projectId, UserId = userId, Role = ProjectRole.Admin });
            _logger.LogInformation("Added creator {UserId} as admin of project {ProjectId}", userId, projectId);
        }
    }

    public async Task<IReadOnlyList<ProjectMemberDto>> ListAsync(long projectId)
    {
        var members = await _members.GetByProjectAsync(projectId);
        return members.Select(ToDto).ToList();
    }

    public async Task<ProjectMemberDto?> AddAsync(long projectId, AddProjectMemberDto dto)
    {
        var user = await _users.GetByIdAsync(dto.UserId);
        if (user is null)
        {
            return null;
        }

        var existing = await _members.GetAsync(projectId, dto.UserId);
        if (existing is not null)
        {
            existing.Role = (ProjectRole)dto.Role;
            await _members.UpdateAsync(existing);
            existing.User = user;
            return ToDto(existing);
        }

        var member = await _members.AddAsync(new ProjectMember
        {
            ProjectId = projectId,
            UserId = dto.UserId,
            Role = (ProjectRole)dto.Role,
        });
        member.User = user;
        return ToDto(member);
    }

    public async Task<bool> UpdateRoleAsync(long projectId, Guid userId, int role)
    {
        var member = await _members.GetAsync(projectId, userId);
        if (member is null)
        {
            return false;
        }

        // Don't allow demoting the last admin — a project must always have one.
        if (member.Role == ProjectRole.Admin && (ProjectRole)role != ProjectRole.Admin
            && await _members.CountAdminsAsync(projectId) <= 1)
        {
            return false;
        }

        member.Role = (ProjectRole)role;
        await _members.UpdateAsync(member);
        return true;
    }

    public async Task<bool> RemoveAsync(long projectId, Guid userId)
    {
        var member = await _members.GetAsync(projectId, userId);
        if (member is null)
        {
            return false;
        }
        // Don't allow removing the last admin.
        if (member.Role == ProjectRole.Admin && await _members.CountAdminsAsync(projectId) <= 1)
        {
            return false;
        }
        return await _members.RemoveAsync(projectId, userId);
    }

    private static ProjectMemberDto ToDto(ProjectMember m) => new()
    {
        ProjectId = m.ProjectId,
        UserId = m.UserId,
        Username = m.User?.Username ?? "",
        Email = m.User?.Email ?? "",
        DisplayName = DisplayName(m.User),
        ProfileImageUrl = m.User?.ProfileImageUrl,
        Role = (int)m.Role,
    };

    private static string DisplayName(DataAccess.PlannerContext.Entities.Account.User? u)
    {
        if (u is null) return "";
        var full = $"{u.FirstName} {u.LastName}".Trim();
        return string.IsNullOrWhiteSpace(full) ? u.Username : full;
    }
}
