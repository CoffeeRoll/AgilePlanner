using AgilePlanner.ApiService.Repositories.Interfaces;
using AgilePlanner.ApiService.Services.Interfaces;
using AgilePlanner.Dtos.Planner;
using Microsoft.Extensions.Logging;
using System;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Services;

/// <summary>
/// Planning poker: project members cast hidden point estimates on a card, reveal them
/// together, then apply an agreed value to the card's story points.
/// </summary>
public class PokerService(
    IPokerVoteRepository _votes,
    ICardRepository _cards,
    IUserRepository _users,
    ILogger<PokerService> _logger) : IPokerService
{
    /// <summary>Votes for a card; values are masked unless revealed or the viewer's own.</summary>
    public async Task<PokerStateDto?> GetStateAsync(long cardId, Guid? viewerId)
    {
        var card = await _cards.GetByIdAsync(cardId);
        if (card is null)
        {
            return null;
        }

        var votes = await _votes.GetForCardAsync(cardId);
        var state = new PokerStateDto { Revealed = card.PokerRevealed };
        foreach (var vote in votes)
        {
            var user = await _users.GetByIdAsync(vote.UserId);
            var name = user is null
                ? "Unknown"
                : string.IsNullOrWhiteSpace($"{user.FirstName} {user.LastName}".Trim())
                    ? user.Username
                    : $"{user.FirstName} {user.LastName}".Trim();
            state.Votes.Add(new PokerVoterDto
            {
                UserId = vote.UserId,
                DisplayName = name,
                ProfileImageUrl = user?.ProfileImageUrl,
                Points = card.PokerRevealed || vote.UserId == viewerId ? vote.Points : null,
            });
        }
        return state;
    }

    public async Task<bool> CastAsync(long cardId, Guid userId, int points)
    {
        if (await _cards.GetByIdAsync(cardId) is null)
        {
            return false;
        }
        await _votes.UpsertAsync(cardId, userId, Math.Max(0, points));
        return true;
    }

    public async Task<bool> RevealAsync(long cardId)
    {
        var card = await _cards.GetByIdAsync(cardId);
        if (card is null)
        {
            return false;
        }
        card.PokerRevealed = true;
        await _cards.UpdateAsync(card);
        _logger.LogInformation("Poker votes revealed for card {CardId}", cardId);
        return true;
    }

    /// <summary>Clears all votes and hides values again, ready for a fresh round.</summary>
    public async Task<bool> ClearAsync(long cardId)
    {
        var card = await _cards.GetByIdAsync(cardId);
        if (card is null)
        {
            return false;
        }
        await _votes.ClearForCardAsync(cardId);
        card.PokerRevealed = false;
        await _cards.UpdateAsync(card);
        return true;
    }
}
