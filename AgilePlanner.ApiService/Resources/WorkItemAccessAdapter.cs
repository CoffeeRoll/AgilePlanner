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
/// Read-only work-item access for plugins. The project scope is enforced HERE, not
/// trusted from the caller: an item from another project is reported as missing.
/// </summary>
/// <remarks>
/// Kept working, not deleted: an out-of-tree plugin built against the obsolete contract
/// should get a compiler warning telling it what to move to, not a DI failure at startup.
/// </remarks>
[Obsolete("Backs the obsolete IWorkItemAccess. New code uses IPluginData<TPlugin>.")]
public sealed class WorkItemAccessAdapter(ICardService _cards) : IWorkItemAccess
{
    public async Task<CardDto?> GetAsync(long projectId, long cardId, CancellationToken ct)
    {
        var card = await _cards.GetDtoAsync(cardId);
        return card is null || card.ProjectId != projectId ? null : card;
    }
}
