using AgilePlanner.ApiService.Repositories.Interfaces;
using AgilePlanner.ApiService.Services.Interfaces;
using AgilePlanner.Dtos.Planner;
using AgilePlanner.PluginSdk;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Resources;

/// <summary>
/// Display identity (name + avatar) for user ids a plugin already holds.
/// </summary>
public sealed class UserDirectoryAdapter(IUserRepository _users) : IUserDirectory
{
    public async Task<IReadOnlyDictionary<Guid, UserSummary>> GetAsync(
        IReadOnlyCollection<Guid> userIds, CancellationToken ct)
    {
        if (userIds.Count == 0)
        {
            return new Dictionary<Guid, UserSummary>();
        }
        var users = await _users.GetByIdsAsync(userIds.Distinct().ToList());
        return users.ToDictionary(
            u => u.Id,
            u =>
            {
                var fullName = $"{u.FirstName} {u.LastName}".Trim();
                return new UserSummary(u.Id, fullName.Length > 0 ? fullName : u.Username, u.ProfileImageUrl);
            });
    }
}
