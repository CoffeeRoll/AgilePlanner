using AgilePlanner.ApiService.Repositories.Interfaces;
using AgilePlanner.ApiService.Services.Interfaces;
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
    IMembershipRepository _members,
    IUserRepository _users,
    IProjectRepository _projects,
    ProjectGraphCache _projectGraph,
    ILogger<ProjectMemberService> _logger) : IProjectMemberService
{
    /// <summary>
    /// Resolves the application user id for the signed-in principal. Tries the Keycloak
    /// subject id (the JWT 'sub', which some handlers remap to NameIdentifier) first, then
    /// falls back to matching the preferred_username/name against the seeded app users.
    /// Creates the profile on first sight — see <see cref="ProvisionAsync"/>.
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
            var match = await _users.GetByUsernameOrEmailAsync(username);
            if (match is not null)
            {
                // An account seeded (or imported) before it had an identity provider id, now
                // being claimed by the person it belongs to. Adopt the subject so the lookup
                // above wins next time and stays right if they are renamed.
                if (!string.IsNullOrEmpty(idpId) && string.IsNullOrEmpty(match.IdentityProviderId))
                {
                    match.IdentityProviderId = idpId;
                    await _users.UpdateAsync(match);
                }
                return match.Id;
            }
        }

        return string.IsNullOrEmpty(idpId) ? null : await ProvisionAsync(idpId, principal);
    }

    /// <summary>
    /// Creates the application profile for a realm user who has never signed in before, from
    /// the claims in their token.
    /// <para>
    /// The realm IS the user directory: an account exists there or it does not, and there is
    /// no second place to enrol people. Without this, a user added in Keycloak authenticates
    /// successfully and then has no profile — invisible in the member picker, unassignable,
    /// and served a 404 from "users/me" — with nothing in the product to fix it.
    /// </para>
    /// <para>
    /// This grants no access. A new profile has no project memberships and neither creator
    /// flag, so they can see nothing until an admin adds them; system admin is read from the
    /// realm role on every request and never from this row.
    /// </para>
    /// </summary>
    private async Task<Guid?> ProvisionAsync(string idpId, ClaimsPrincipal principal)
    {
        string? Claim(params string[] names)
        {
            foreach (var name in names)
            {
                var value = principal.FindFirst(name)?.Value;
                if (!string.IsNullOrWhiteSpace(value))
                {
                    return value;
                }
            }
            return null;
        }

        // Username and email are required columns. A token without either is not something we
        // can build a profile from, so fall back rather than persist a placeholder identity.
        var username = Claim("preferred_username", ClaimTypes.Name) ?? Claim(ClaimTypes.Email, "email");
        var email = Claim("email", ClaimTypes.Email);
        if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(email))
        {
            _logger.LogWarning(
                "Cannot provision a profile for subject {Subject}: the token carries no {Missing} claim.",
                idpId, string.IsNullOrWhiteSpace(username) ? "username" : "email");
            return null;
        }

        try
        {
            var created = await _users.AddAsync(new DataAccess.PlannerContext.Entities.Account.User
            {
                Id = Guid.NewGuid(),
                IdentityProviderId = idpId,
                Username = username,
                Email = email,
                FirstName = Claim("given_name", ClaimTypes.GivenName),
                LastName = Claim("family_name", ClaimTypes.Surname),
            });
            _logger.LogInformation("Provisioned an application profile for '{Username}' on first sign-in.", username);
            return created.Id;
        }
        catch (Exception ex)
        {
            // Two requests from the same new user can race here; the unique index on
            // IdentityProviderId means one insert loses. That is the intended outcome, so
            // re-read rather than fail the request that lost.
            var existing = await _users.GetByIdentityProviderIdAsync(idpId);
            if (existing is not null)
            {
                return existing.Id;
            }
            _logger.LogError(ex, "Could not provision an application profile for '{Username}'.", username);
            return null;
        }
    }

    public async Task<ProjectRole?> GetRoleAsync(long projectId, Guid userId)
    {
        var member = await _members.GetAsync(projectId, userId);
        return member?.Role;
    }

    /// <summary>Read access: any member, any signed-in user when the project is public, or
    /// any member of an ancestor PROGRAM (program membership sees the whole subtree). A
    /// PROGRAM is additionally readable by members of every project in its subtree — they
    /// must see its plan to parent their epics to its Program Epics. Neither hierarchy
    /// grant ever conveys edit rights.</summary>
    public async Task<bool> CanAccessAsync(long projectId, ClaimsPrincipal? principal)
    {
        var userId = await ResolveUserIdAsync(principal);
        return userId is not null && await CanAccessAsync(projectId, userId.Value);
    }

    public async Task<bool> CanAccessAsync(long projectId, Guid userId)
    {
        if (await _members.GetAsync(projectId, userId) is not null)
        {
            return true;
        }
        var project = await _projects.GetByIdAsync(projectId);
        if (project?.IsPublic == true)
        {
            return true;
        }
        return await IsMemberOfAncestorProgramAsync(projectId, userId, requireEdit: false)
            || await IsMemberUnderProgramAsync(projectId, userId);
    }

    /// <summary>True when the target is a Program and the user belongs to any project in
    /// its subtree (their project's ancestor chain passes through it).</summary>
    private async Task<bool> IsMemberUnderProgramAsync(long programId, Guid userId)
    {
        var all = await _projectGraph.GetAsync();
        if (!all.TryGetValue(programId, out var program) || program.Type != ProjectType.Program)
        {
            return false;
        }
        var memberOf = await _members.GetProjectIdsForUserAsync(userId);
        return memberOf.Any(id => ProjectHierarchy.AncestorChain(id, all).Contains(programId));
    }

    /// <summary>Walks the ancestor chain looking for a Program the user belongs to.
    /// requireEdit demands a non-Observer role there (the program-timeline write path).</summary>
    private async Task<bool> IsMemberOfAncestorProgramAsync(long projectId, Guid userId, bool requireEdit)
    {
        var all = await _projectGraph.GetAsync();
        foreach (var ancestorId in ProjectHierarchy.AncestorChain(projectId, all))
        {
            if (ancestorId == projectId || !all.TryGetValue(ancestorId, out var ancestor) ||
                ancestor.Type != ProjectType.Program)
            {
                continue;
            }
            var member = await _members.GetAsync(ancestorId, userId);
            if (member is not null && (!requireEdit || member.Role != ProjectRole.Observer))
            {
                return true;
            }
        }
        return false;
    }

    public async Task<bool> CanPlanViaProgramAsync(long projectId, ClaimsPrincipal? principal)
    {
        var userId = await ResolveUserIdAsync(principal);
        return userId is not null && await IsMemberOfAncestorProgramAsync(projectId, userId.Value, requireEdit: true);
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
    {
        var direct = await _members.GetProjectIdsForUserAsync(userId);
        var all = await _projectGraph.GetAsync();
        var result = new HashSet<long>(direct);

        // Membership in a PROGRAM extends read access to its whole subtree.
        foreach (var id in direct)
        {
            if (all.TryGetValue(id, out var p) && p.Type == ProjectType.Program)
            {
                result.UnionWith(ProjectHierarchy.SubtreeIds(id, all));
            }
        }
        return result.ToList();
    }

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
        if (u is null)
        {
            return "";
        }

        var full = $"{u.FirstName} {u.LastName}".Trim();
        return string.IsNullOrWhiteSpace(full) ? u.Username : full;
    }
}
