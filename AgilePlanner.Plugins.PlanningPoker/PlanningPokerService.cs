using AgilePlanner.Plugins.PlanningPoker.Data;
using AgilePlanner.PluginSdk;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace AgilePlanner.Plugins.PlanningPoker;

public interface IPlanningPokerService
{
    Task<long?> GetProjectIdAsync(long sessionId);
    Task<Guid?> GetFacilitatorAsync(long sessionId);
    Task<IReadOnlyList<PokerSessionSummaryDto>> GetOpenSessionsAsync(long projectId, CancellationToken ct);
    Task<PokerSessionDto> CreateAsync(long projectId, Guid facilitatorId, string facilitatorName, CancellationToken ct);
    Task<PokerSessionDto?> GetSessionAsync(long sessionId, Guid? viewerId, CancellationToken ct);
    Task<bool> SelectCardAsync(long sessionId, long cardId, CancellationToken ct);
    Task<bool> CastAsync(long sessionId, Guid userId, string value);
    Task<bool> RevealAsync(long sessionId);
    Task<bool> ClearAsync(long sessionId);
    Task<bool> ApplyPointsAsync(long sessionId, int points, string actor, CancellationToken ct);
    Task<bool> EndAsync(long sessionId);
}

/// <summary>
/// Planning-poker rooms: a member starts a session (one per user per project — creating again
/// rejoins the same room), others join it, and everyone votes with hidden values on the task
/// the FACILITATOR selects. Only the facilitator reveals, applies points, and ends the room;
/// ending hard-deletes it and its votes. The deck is Fibonacci 0–21 plus "coffee" (needs more
/// discussion) and "?" (not enough information) — non-numeric votes are excluded from the
/// suggested average.
/// </summary>
/// <remarks>Owned entirely by this plugin. The three touch-points on core data go through the
/// SDK's narrow seams: <see cref="IWorkItemAccess"/> to read (and project-scope-validate) the task
/// being pointed, <see cref="IEstimateWriter"/> to write the agreed points, and
/// <see cref="IUserDirectory"/> to put names and avatars on votes.</remarks>
public class PlanningPokerService(
    IPokerSessionRepository _sessions,
    IPokerVoteRepository _votes,
    IWorkItemAccess _workItems,
    IEstimateWriter _estimates,
    IUserDirectory _users,
    ILogger<PlanningPokerService> _logger) : IPlanningPokerService
{
    /// <summary>The deck. Server-validated so garbage never lands in a round.</summary>
    private static readonly HashSet<string> AllowedValues =
        ["0", "1", "2", "3", "5", "8", "13", "21", "coffee", "?"];

    public async Task<long?> GetProjectIdAsync(long sessionId)
        => (await _sessions.GetByIdAsync(sessionId))?.ProjectId;

    public async Task<Guid?> GetFacilitatorAsync(long sessionId)
        => (await _sessions.GetByIdAsync(sessionId))?.FacilitatorUserId;

    public async Task<IReadOnlyList<PokerSessionSummaryDto>> GetOpenSessionsAsync(long projectId, CancellationToken ct)
    {
        var summaries = new List<PokerSessionSummaryDto>();
        foreach (var session in await _sessions.GetByProjectAsync(projectId))
        {
            var card = session.CurrentCardId is long cardId
                ? await _workItems.GetAsync(session.ProjectId, cardId, ct)
                : null;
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
    public async Task<PokerSessionDto> CreateAsync(
        long projectId, Guid facilitatorId, string facilitatorName, CancellationToken ct)
    {
        var existing = await _sessions.GetByProjectAndFacilitatorAsync(projectId, facilitatorId);
        if (existing is not null)
        {
            return (await GetSessionAsync(existing.Id, facilitatorId, ct))!;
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
        return (await GetSessionAsync(session.Id, facilitatorId, ct))!;
    }

    /// <summary>Room state personalized to the viewer: their steering rights, their own vote,
    /// and everyone else's votes masked until revealed.</summary>
    public async Task<PokerSessionDto?> GetSessionAsync(long sessionId, Guid? viewerId, CancellationToken ct)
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
            CurrentCard = session.CurrentCardId is long cardId
                ? await _workItems.GetAsync(session.ProjectId, cardId, ct)
                : null,
        };

        var users = await _users.GetAsync(votes.Select(v => v.UserId).Distinct().ToList(), ct);
        foreach (var vote in votes)
        {
            users.TryGetValue(vote.UserId, out var user);
            dto.Votes.Add(new PokerVoterDto
            {
                UserId = vote.UserId,
                DisplayName = user?.DisplayName ?? "Unknown",
                ProfileImageUrl = user?.ProfileImageUrl,
                Value = session.Revealed || vote.UserId == viewerId ? vote.Value : null,
            });
        }
        return dto;
    }

    /// <summary>Facilitator picks the task: resets the round (votes cleared, face-down). The
    /// card must exist in the room's project — enforced by the project-scoped work-item read.</summary>
    public async Task<bool> SelectCardAsync(long sessionId, long cardId, CancellationToken ct)
    {
        var session = await _sessions.GetByIdAsync(sessionId);
        if (session is null)
        {
            return false;
        }
        if (await _workItems.GetAsync(session.ProjectId, cardId, ct) is null)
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

    /// <summary>Writes the agreed points to the current task — a narrow update through the SDK's
    /// estimate seam, so nothing else on the card is touched.</summary>
    public async Task<bool> ApplyPointsAsync(long sessionId, int points, string actor, CancellationToken ct)
    {
        var session = await _sessions.GetByIdAsync(sessionId);
        if (session is null || session.CurrentCardId is not long cardId)
        {
            return false;
        }
        if (!await _estimates.SetStoryPointsAsync(session.ProjectId, cardId, points, actor, ct))
        {
            return false;
        }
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
