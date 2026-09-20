using AgilePlanner.DataAccess.PlannerContext.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using System.Text.Json;

namespace AgilePlanner.Tests;

/// <summary>
/// The real <see cref="ApplicationDbContext"/> on EF's in-memory provider - enough for anything whose
/// behaviour lives in the change tracker rather than in SQL.
/// </summary>
public static class InMemoryDb
{
    /// <summary>
    /// One concession to the provider: it has no jsonb mapping, so without help the conventions treat
    /// <see cref="JsonDocument"/> as a related ENTITY rather than a column and the model won't build.
    /// Stored as text instead; nothing under test can tell the difference.
    /// </summary>
    private sealed class TestContext(DbContextOptions<ApplicationDbContext> options)
        : ApplicationDbContext(options)
    {
        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            // Second concession: card type ids are CHOSEN, not generated. The built-ins are seeded by
            // migration with ids equal to their enum values (Task = 0), and a card's CardTypeId is a
            // FK to those. The in-memory provider treats a key of 0 as "unset" and generates one, so
            // seeding the built-ins the way the database has them makes Task collide with Bug.
            modelBuilder.Entity<AgilePlanner.DataAccess.PlannerContext.Entities.Planner.CardTypeDefinition>()
                .Property(t => t.Id)
                .ValueGeneratedNever();

            var asText = new ValueConverter<JsonDocument, string>(
                d => d.RootElement.GetRawText(),
                s => JsonDocument.Parse(s, default(JsonDocumentOptions)));

            var entityTypes = modelBuilder.Model.GetEntityTypes()
                .Select(e => e.ClrType)
                .Where(t => t != typeof(JsonDocument))
                .Distinct()
                .ToList();

            foreach (var clrType in entityTypes)
            {
                foreach (var property in clrType.GetProperties()
                             .Where(p => p.PropertyType == typeof(JsonDocument)))
                {
                    modelBuilder.Entity(clrType).Property(property.Name).HasConversion(asText);
                }
            }
        }
    }

    /// <summary>
    /// A context over an isolated store. Pass a name unique to the test (its own name works)
    /// so tests can't see each other's rows.
    /// </summary>
    public static ApplicationDbContext NewContext(string name) =>
        new TestContext(new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(name)
            .ConfigureWarnings(w => w.Ignore(Microsoft.EntityFrameworkCore.Diagnostics
                .InMemoryEventId.TransactionIgnoredWarning))
            .Options);
}
