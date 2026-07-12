using AgilePlanner.ApiService.Repositories.Interfaces;
using AgilePlanner.ApiService.Services.Interfaces;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using AgilePlanner.Dtos.Planner;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Services;

/// <summary>
/// Planning-poker rooms: a member starts a session (one per user per project — creating again
/// rejoins the same room), others join it, and everyone votes with hidden values on the task
/// the FACILITATOR selects. Only the facilitator reveals, applies points, and ends the room;
/// ending hard-deletes it and its votes. The deck is Fibonacci 0–21 plus "coffee" (needs more
/// discussion) and "?" (not enough information) — non-numeric votes are excluded from the
/// suggested average.
/// </summary>
public class PlanningPokerService(
    IPlanningPokerSessionRepository _sessions,
    IPlanningPokerVoteRepository _votes,
    ICardRepository _cards,
    ICardService _cardService,
    IUserRepository _users,
    ILogger<PlanningPokerService> _logger) : IPlanningPokerService
{
    /// <summary>The deck. Server-validated so garbage never lands in a round.</summary>
    private static readonly HashSet<string> AllowedValues =
        ["0", "1", "2", "3", "5", "8", "13", "21", "coffee", "?"];

    public async Task<long?> GetProjectIdAsync(long sessionId)
        => (await _sessions.GetByIdAsync(sessionId))?.ProjectId;

    public async Task<Guid?> GetFacilitatorAsync(long sessionId)
        => (await _sessions.GetByIdAsync(sessionId))?.FacilitatorUserId;

    public async Task<IReadOnlyList<PokerSessionSummaryDto>> GetOpenSessionsAsync(long projectId)
    {
        var summaries = new List<PokerSessionSummaryDto>();
        foreach (var session in await _sessions.GetByProjectAsync(projectId))
        {
            var card = session.CurrentCardId is long cardId ? await _cardService.GetDtoAsync(cardId) : null;
            summaries.Add(new PokerSessionSummaryDto
            {
                Id = session.Id,
                ProjectId = session.ProjectId,
                FacilitatorName = session.CreatedByName,
                CreatedAt = session.CreatedAt,
                CurrentCardRef = card is null ? null : $"{card.ProjectKey}-{card.Number}",
                CurrentCardTitle = card?.Title,
                VoterCount = await _votes.CountForSessionAsync(session.Id),
            });
        }
        return summaries;
    }

    /// <summary>Creates the caller's room, or returns their existing one — one per user per
    /// project, so "create room" is idempotent.</summary>
    public async Task<PokerSessionDto> CreateAsync(long projectId, Guid facilitatorId, string facilitatorName)
    {
        var existing = await _sessions.GetByProjectAndFacilitatorAsync(projectId, facilitatorId);
        if (existing is not null)
        {
            return (await GetSessionAsync(existing.Id, facilitatorId))!;
        }

        var session = await _sessions.AddAsync(new PokerSession
        {
            ProjectId = projectId,
            FacilitatorUserId = facilitatorId,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow,
            CreatedByName = facilitatorName,
        });
        _logger.LogInformation("Poker room {SessionId} started in project {ProjectId} by {Facilitator}",
            session.Id, projectId, facilitatorName);
        return (await GetSessionAsync(session.Id, facilitatorId))!;
    }

    /// <summary>Room state personalized to the viewer: their steering rights, their own vote,
    /// and everyone else's votes masked until revealed.</summary>
    public async Task<PokerSessionDto?> GetSessionAsync(long sessionId, Guid? viewerId)
    {
        var session = await _sessions.GetByIdAsync(sessionId);
        if (session is null)
        {
            return null;
        }

        var votes = await _votes.GetForSessionAsync(sessionId);
        var dto = new PokerSessionDto
        {
            Id = session.Id,
            ProjectId = session.ProjectId,
            FacilitatorUserId = session.FacilitatorUserId,
            FacilitatorName = session.CreatedByName,
            CreatedAt = session.CreatedAt,
            Revealed = session.Revealed,
            IsFacilitator = viewerId == session.FacilitatorUserId,
            MyVote = votes.FirstOrDefault(v => v.UserId == viewerId)?.Value,
            CurrentCard = session.CurrentCardId is long cardId ? await _cardService.GetDtoAsync(cardId) : null,
        };

        var users = (await _users.GetByIdsAsync(votes.Select(v => v.UserId).Distinct().ToList()))
            .ToDictionary(u => u.Id);
        foreach (var vote in votes)
        {
            users.TryGetValue(vote.UserId, out var user);
            var fullName = user is null ? "" : $"{user.FirstName} {user.LastName}".Trim();
            dto.Votes.Add(new PokerVoterDto
            {
                UserId = vote.UserId,
                DisplayName = user is null ? "Unknown" : fullName.Length > 0 ? fullName : user.Username,
                ProfileImageUrl = user?.ProfileImageUrl,
                Value = session.Revealed || vote.UserId == viewerId ? vote.Value : null,
            });
        }
        return dto;
    }

    /// <summary>Facilitator picks the task: resets the round (votes cleared, face-down).</summary>
    public async Task<bool> SelectCardAsync(long sessionId, long cardId)
    {
        var session = await _sessions.GetByIdAsync(sessionId);
        if (session is null)
        {
            return false;
        }
        var card = await _cards.GetByIdAsync(cardId);
        if (card is null || card.ProjectId != session.ProjectId)
        {
            return false;
        }
        session.CurrentCardId = cardId;
        session.Revealed = false;
        await _votes.ClearForSessionAsync(sessionId);
        await _sessions.UpdateAsync(session);
        return true;
    }

    public async Task<bool> CastAsync(long sessionId, Guid userId, string value)
    {
        var session = await _sessions.GetByIdAsync(sessionId);
        if (session is null || session.CurrentCardId is null || !AllowedValues.Contains(value))
        {
            return false;
        }
        await _votes.UpsertAsync(sessionId, userId, value);
        return true;
    }

    public async Task<bool> RevealAsync(long sessionId)
    {
        var session = await _sessions.GetByIdAsync(sessionId);
        if (session is null)
        {
            return false;
        }
        session.Revealed = true;
        await _sessions.UpdateAsync(session);
        return true;
    }

    /// <summary>Clears the round for a re-vote on the same task.</summary>
    public async Task<bool> ClearAsync(long sessionId)
    {
        var session = await _sessions.GetByIdAsync(sessionId);
        if (session is null)
        {
            return false;
        }
        await _votes.ClearForSessionAsync(sessionId);
        session.Revealed = false;
        await _sessions.UpdateAsync(session);
        return true;
    }

    /// <summary>Writes the agreed points to the current task — a narrow update, so nothing
    /// else on the card is touched.</summary>
    public async Task<bool> ApplyPointsAsync(long sessionId, int points)
    {
        var session = await _sessions.GetByIdAsync(sessionId);
        if (session is null || session.CurrentCardId is not long cardId)
        {
            return false;
        }
        var card = await _cards.GetByIdAsync(cardId);
        if (card is null)
        {
            return false;
        }
        card.StoryPoints = Math.Max(0, points);
        card.UpdatedAt = DateTime.UtcNow;
        await _cards.UpdateAsync(card);
        _logger.LogInformation("Poker room {SessionId} applied {Points} points to card {CardId}",
            sessionId, points, cardId);
        return true;
    }

    /// <summary>Ends the room: hard-deletes it and every vote, so nothing lingers in the DB.
    /// Idempotent — a second call finds nothing and reports not-found.</summary>
    public async Task<bool> EndAsync(long sessionId)
    {
        var session = await _sessions.GetByIdAsync(sessionId);
        if (session is null)
        {
            return false;
        }
        await _votes.ClearForSessionAsync(sessionId);
        await _sessions.DeleteAsync(session);
        _logger.LogInformation("Poker room {SessionId} ended and removed", sessionId);
        return true;
    }
}
