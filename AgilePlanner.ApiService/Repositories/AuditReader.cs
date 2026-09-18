using AgilePlanner.DataAccess.PlannerContext.Data;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Repositories;

/// <summary>
/// Who did something to a record, and when.
/// </summary>
public readonly record struct AuditActorStamp(string UserName, DateTime At);

/// <summary>
/// Reads the universal audit trail (Specs/PluginDataAccess.md section F) for attribution.
/// </summary>
/// <remarks>
/// Deliberately narrow: one batched question - "who last did X to these records?" - rather than a
/// general audit-query surface. The trail is written for everything; a full log viewer is its own
/// feature and is still outstanding. This exists so the Archive can say "deleted by alice" instead
/// of just "deleted".
/// </remarks>
public sealed class AuditReader(ApplicationDbContext _db)
{
    /// <summary>
    /// The most recent actor per entity id for one action, in ONE query. Ids with no entry are
    /// absent - rows can predate the trail, and callers must render that as "no name" rather than
    /// guessing at one.
    /// </summary>
    public async Task<IReadOnlyDictionary<long, AuditActorStamp>> LatestAsync(
        string entityName, string action, IReadOnlyCollection<long> entityIds)
    {
        if (entityIds.Count == 0)
        {
            return new Dictionary<long, AuditActorStamp>();
        }

        var rows = await _db.AuditEntries
            .Where(a => a.EntityName == entityName && a.Action == action && entityIds.Contains(a.EntityId))
            .Select(a => new { a.EntityId, a.UserId, a.Timestamp })
            .ToListAsync();

        // "Most recent wins" resolved in memory: a card can be deleted, restored and deleted again,
        // and the latest deletion is the one being looked at.
        return rows
            .GroupBy(r => r.EntityId)
            .ToDictionary(
                g => g.Key,
                g =>
                {
                    var latest = g.OrderByDescending(r => r.Timestamp).First();
                    return new AuditActorStamp(latest.UserId, latest.Timestamp);
                });
    }
}
