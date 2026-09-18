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
/// The one core mutation plugins may perform: writing an agreed estimate onto a work
/// item. Deliberately a field-level update - nothing else on the card is touched.
/// </summary>
/// <remarks>
/// Note what this does NOT do, and why it is superseded: it writes through the repository,
/// so it bypasses the card service's invariants and lifecycle hooks, and it takes the actor as a
/// STRING with no principal to check anything against.
/// </remarks>
[Obsolete("Backs the obsolete IEstimateWriter. New code uses IPluginData<TPlugin>.")]
public sealed class EstimateWriterAdapter(
    ICardRepository _cards,
    ILogger<EstimateWriterAdapter> _logger) : IEstimateWriter
{
    public async Task<bool> SetStoryPointsAsync(
        long projectId, long cardId, int points, string actor, CancellationToken ct)
    {
        var card = await _cards.GetByIdAsync(cardId);
        if (card is null || card.ProjectId != projectId)
        {
            return false;
        }
        card.StoryPoints = Math.Max(0, points);
        card.UpdatedAt = DateTime.UtcNow;
        await _cards.UpdateAsync(card);
        _logger.LogInformation("{Actor} set story points of card {CardId} to {Points} (plugin estimate)",
            actor, cardId, card.StoryPoints);
        return true;
    }
}
