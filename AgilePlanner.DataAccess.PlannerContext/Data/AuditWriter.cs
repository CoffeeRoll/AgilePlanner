using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace AgilePlanner.DataAccess.PlannerContext.Data;

/// <summary>
/// Turns EF's change tracker into <see cref="AuditEntry"/> rows. Sits at the single chokepoint every
/// write already passes through, so the trail cannot be bypassed by forgetting to call something -
/// which is the whole point of doing it here rather than in each service.
/// </summary>
internal static class AuditWriter
{
    /// <summary>
    /// Property names whose VALUES are never recorded. Matched case-insensitively as
    /// substrings, so "PasswordHash" and "RefreshToken" are both covered.
    /// </summary>
    private static readonly string[] SensitiveNameFragments =
        ["password", "token", "secret", "apikey", "credential"];

    /// <summary>
    /// An audit row plus the entry it came from, so generated keys can be read back after
    /// the save that produces them.
    /// </summary>
    internal sealed record Pending(AuditEntry Row, EntityEntry Source, bool KeyPendingGeneration);

    /// <summary>
    /// Snapshots everything about to change. Called BEFORE saving, because that is the only moment
    /// original values still exist for updates and deletes.
    /// </summary>
    internal static List<Pending> Collect(ChangeTracker tracker, AuditActor actor)
    {
        var now = DateTime.UtcNow;
        var pending = new List<Pending>();

        foreach (var entry in tracker.Entries())
        {
            // Never audit the audit log: it would double every write and recurse.
            if (entry.Entity is AuditEntry)
            {
                continue;
            }
            if (entry.State is not (EntityState.Added or EntityState.Modified or EntityState.Deleted))
            {
                continue;
            }

            var (action, changes) = entry.State switch
            {
                EntityState.Added => (AuditAction.Created, DescribeCurrent(entry)),
                EntityState.Deleted => (AuditAction.Deleted, DescribeCurrent(entry)),
                _ => DescribeModification(entry),
            };

            // A modification that changed nothing meaningful isn't worth a row.
            if (changes is null)
            {
                continue;
            }

            var (id, key, generated) = ReadKey(entry);
            pending.Add(new Pending(
                new AuditEntry
                {
                    EntityName = entry.Metadata.ClrType.Name,
                    EntityId = id,
                    EntityKey = key,
                    Action = action,
                    UserId = actor.UserId,
                    Source = actor.Source,
                    PluginName = actor.PluginName,
                    ProjectId = ReadProjectId(entry),
                    Timestamp = now,
                    Changes = JsonDocument.Parse(changes.ToJsonString()),
                },
                entry,
                generated));
        }

        return pending;
    }

    /// <summary>
    /// Fills in keys that the database generated during the save.
    /// </summary>
    internal static void ResolveGeneratedKeys(List<Pending> pending)
    {
        foreach (var p in pending.Where(p => p.KeyPendingGeneration))
        {
            var (id, key, _) = ReadKey(p.Source);
            p.Row.EntityId = id;
            p.Row.EntityKey = key;
        }
    }

    /// <summary>
    /// All current values - used for creates and deletes, where "what changed" is
    /// "everything".
    /// </summary>
    private static JsonObject DescribeCurrent(EntityEntry entry)
    {
        var values = new JsonObject();
        foreach (var prop in entry.Properties)
        {
            // A deleted entry's CurrentValues are gone; its originals are what mattered.
            var value = entry.State == EntityState.Deleted ? prop.OriginalValue : prop.CurrentValue;
            values[prop.Metadata.Name] = ToNode(prop.Metadata.Name, value);
        }
        return values;
    }

    /// <summary>
    /// Only the properties that actually changed, each with before and after. Returns null
    /// when nothing did, so a no-op save doesn't litter the trail.
    /// </summary>
    private static (string Action, JsonObject? Changes) DescribeModification(EntityEntry entry)
    {
        var changes = new JsonObject();
        var softDeleted = false;

        foreach (var prop in entry.Properties.Where(p => p.IsModified))
        {
            // EF marks a property modified even when the value is unchanged (e.g. after Update()),
            // so compare rather than trust the flag.
            if (Equals(prop.OriginalValue, prop.CurrentValue))
            {
                continue;
            }
            changes[prop.Metadata.Name] = new JsonObject
            {
                ["from"] = ToNode(prop.Metadata.Name, prop.OriginalValue),
                ["to"] = ToNode(prop.Metadata.Name, prop.CurrentValue),
            };
            if (prop.Metadata.Name == "IsDeleted" && prop.CurrentValue is true)
            {
                softDeleted = true;
            }
        }

        if (changes.Count == 0)
        {
            return (AuditAction.Updated, null);
        }
        // A soft delete is a delete as far as anyone reading this is concerned.
        return (softDeleted ? AuditAction.Deleted : AuditAction.Updated, changes);
    }

    /// <summary>
    /// The record's key: as a long when it is one, always as text, and whether the
    /// database still has to generate it.
    /// </summary>
    private static (long Id, string? Key, bool PendingGeneration) ReadKey(EntityEntry entry)
    {
        var keyProps = entry.Metadata.FindPrimaryKey()?.Properties;
        if (keyProps is null || keyProps.Count == 0)
        {
            return (0, null, false);
        }

        var parts = keyProps.Select(p => entry.Property(p.Name).CurrentValue).ToList();
        var text = string.Join("|", parts.Select(v => v?.ToString() ?? ""));

        // A single long key is the common case and the useful one to index/filter on.
        long id = parts.Count == 1 && parts[0] is long l ? l : 0;

        // Store-generated keys are still 0/empty before the insert lands.
        var pendingGeneration = entry.State == EntityState.Added
            && parts.Count == 1
            && (parts[0] is long and 0 || parts[0] is Guid g && g == Guid.Empty);

        return (id, text, pendingGeneration);
    }

    /// <summary>
    /// The owning project, so an audit trail can be read per project. Project itself is
    /// its own owner.
    /// </summary>
    private static long? ReadProjectId(EntityEntry entry)
    {
        if (entry.Entity is Project project)
        {
            return project.Id == 0 ? null : project.Id;
        }
        var prop = entry.Properties.FirstOrDefault(p => p.Metadata.Name == "ProjectId");
        var value = prop is null
            ? null
            : entry.State == EntityState.Deleted ? prop.OriginalValue : prop.CurrentValue;
        return value as long?;
    }

    /// <summary>
    /// Whether a property's VALUE must never be recorded. Keyed off the property NAME, so
    /// it holds for entities that don't exist yet - no core entity has a matching property today,
    /// which is precisely why this must not quietly stop working.
    /// </summary>
    internal static bool IsSensitive(string propertyName)
        => SensitiveNameFragments.Any(f => propertyName.Contains(f, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Values are stored as JSON, with sensitive ones redacted rather than recorded -
    /// an audit log is read by more people than the table it describes.
    /// </summary>
    private static JsonNode? ToNode(string propertyName, object? value)
    {
        if (value is null)
        {
            return null;
        }
        if (IsSensitive(propertyName))
        {
            return JsonValue.Create("***");
        }
        return value switch
        {
            string s => JsonValue.Create(s),
            bool b => JsonValue.Create(b),
            long l => JsonValue.Create(l),
            int i => JsonValue.Create(i),
            double d => JsonValue.Create(d),
            decimal m => JsonValue.Create(m),
            DateTime dt => JsonValue.Create(dt),
            Guid g => JsonValue.Create(g.ToString()),
            JsonDocument doc => JsonNode.Parse(doc.RootElement.GetRawText()),
            _ => JsonValue.Create(value.ToString()),
        };
    }
}
