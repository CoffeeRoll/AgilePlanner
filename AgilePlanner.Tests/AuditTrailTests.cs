using AgilePlanner.DataAccess.PlannerContext.Data;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using System.Text.Json;

namespace AgilePlanner.Tests;

/// <summary>
/// The universal audit trail: every mutation through ApplicationDbContext is recorded and
/// attributed, whether a person, a plugin, or the system caused it. Run against EF's in-memory
/// provider — enough to exercise the change-tracker logic, which is where the behaviour lives.
/// </summary>
public class AuditTrailTests
{
    /// <summary>
    /// The real context, with one concession to the in-memory provider: it has no jsonb mapping, so
    /// <see cref="JsonDocument"/> columns are stored as text. Nothing under test cares which.
    /// </summary>
    private sealed class TestContext(DbContextOptions<ApplicationDbContext> options)
        : ApplicationDbContext(options)
    {
        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            var asText = new ValueConverter<JsonDocument, string>(
                d => d.RootElement.GetRawText(),
                s => JsonDocument.Parse(s, default(JsonDocumentOptions)));

            // Without a mapping the conventions treat JsonDocument as a related ENTITY rather than a
            // column, so the conversion has to be declared explicitly on each property.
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

    private static ApplicationDbContext NewContext(string name) =>
        new TestContext(new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(name)
            .ConfigureWarnings(w => w.Ignore(Microsoft.EntityFrameworkCore.Diagnostics
                .InMemoryEventId.TransactionIgnoredWarning))
            .Options);

    private static Project NewProject(string key = "AGP") => new()
    {
        Name = "Demo",
        Key = key,
        CreatedByName = "seed",
        CreatedAt = DateTime.UtcNow,
        UpdatedAt = DateTime.UtcNow,
    };

    private static JsonElement Changes(AuditEntry e) => e.Changes.RootElement;

    [Fact]
    public async Task Creating_a_record_is_audited_with_the_acting_user()
    {
        using var db = NewContext(nameof(Creating_a_record_is_audited_with_the_acting_user));
        db.AuditActor = AuditActor.User("alice");

        db.Projects.Add(NewProject());
        await db.SaveChangesAsync();

        var entry = Assert.Single(await db.AuditEntries.ToListAsync());
        Assert.Equal("Project", entry.EntityName);
        Assert.Equal(AuditAction.Created, entry.Action);
        Assert.Equal("alice", entry.UserId);
        Assert.Equal(AuditSource.User, entry.Source);
        Assert.Null(entry.PluginName);
    }

    [Fact]
    public async Task Updating_records_only_the_properties_that_actually_changed()
    {
        using var db = NewContext(nameof(Updating_records_only_the_properties_that_actually_changed));
        db.AuditActor = AuditActor.User("alice");
        var project = NewProject();
        db.Projects.Add(project);
        await db.SaveChangesAsync();

        project.Name = "Renamed";
        await db.SaveChangesAsync();

        var update = (await db.AuditEntries.ToListAsync()).Single(e => e.Action == AuditAction.Updated);
        var changes = Changes(update);
        // Only Name — an audit row listing every column would bury the actual change.
        Assert.Equal(1, changes.EnumerateObject().Count());
        Assert.Equal("Demo", changes.GetProperty("Name").GetProperty("from").GetString());
        Assert.Equal("Renamed", changes.GetProperty("Name").GetProperty("to").GetString());
    }

    [Fact]
    public async Task A_save_that_changes_nothing_writes_no_audit_row()
    {
        using var db = NewContext(nameof(A_save_that_changes_nothing_writes_no_audit_row));
        db.AuditActor = AuditActor.User("alice");
        var project = NewProject();
        db.Projects.Add(project);
        await db.SaveChangesAsync();

        // Mark it modified without actually altering anything — EF flags the properties, but there
        // is no change to record.
        db.Projects.Update(project);
        await db.SaveChangesAsync();

        Assert.Single(await db.AuditEntries.ToListAsync()); // still just the create
    }

    [Fact]
    public async Task A_soft_delete_is_recorded_as_a_delete()
    {
        using var db = NewContext(nameof(A_soft_delete_is_recorded_as_a_delete));
        db.AuditActor = AuditActor.User("alice");
        var project = NewProject();
        db.Projects.Add(project);
        await db.SaveChangesAsync();

        project.IsDeleted = true;
        await db.SaveChangesAsync();

        // IsDeleted is an implementation detail; whoever reads the trail wants "it was deleted".
        Assert.Contains(await db.AuditEntries.ToListAsync(),
            e => e.Action == AuditAction.Deleted && e.EntityName == "Project");
    }

    [Fact]
    public async Task Generated_keys_are_resolved_after_the_insert()
    {
        using var db = NewContext(nameof(Generated_keys_are_resolved_after_the_insert));
        db.AuditActor = AuditActor.User("alice");

        var project = NewProject();
        db.Projects.Add(project);
        await db.SaveChangesAsync();

        // The key doesn't exist until the insert lands, so the row is completed in a second pass —
        // an audit entry pointing at id 0 would be useless.
        var entry = Assert.Single(await db.AuditEntries.ToListAsync());
        Assert.NotEqual(0, project.Id);
        Assert.Equal(project.Id, entry.EntityId);
        Assert.Equal(project.Id.ToString(), entry.EntityKey);
    }

    [Fact]
    public async Task The_owning_project_is_recorded_so_a_trail_can_be_read_per_project()
    {
        using var db = NewContext(nameof(The_owning_project_is_recorded_so_a_trail_can_be_read_per_project));
        db.AuditActor = AuditActor.User("alice");
        var project = NewProject();
        db.Projects.Add(project);
        await db.SaveChangesAsync();

        db.Requirements.Add(new Requirement
        {
            ProjectId = project.Id,
            Number = 1,
            Title = "Login with SSO",
            CreatedByName = "alice",
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow,
        });
        await db.SaveChangesAsync();

        var entry = (await db.AuditEntries.ToListAsync()).Single(e => e.EntityName == "Requirement");
        Assert.Equal(project.Id, entry.ProjectId);
    }

    [Fact]
    public async Task Plugin_writes_name_both_the_plugin_and_the_user_it_acted_for()
    {
        using var db = NewContext(nameof(Plugin_writes_name_both_the_plugin_and_the_user_it_acted_for));
        db.AuditActor = AuditActor.PluginForUser("Planning poker", "alice");

        db.Projects.Add(NewProject());
        await db.SaveChangesAsync();

        var entry = Assert.Single(await db.AuditEntries.ToListAsync());
        Assert.Equal(AuditSource.Plugin, entry.Source);
        Assert.Equal("Planning poker", entry.PluginName);
        Assert.Equal("alice", entry.UserId); // the person is still the one responsible
    }

    [Fact]
    public async Task A_plugin_acting_alone_is_recorded_with_no_user()
    {
        using var db = NewContext(nameof(A_plugin_acting_alone_is_recorded_with_no_user));
        db.AuditActor = AuditActor.PluginAlone("Auto triage");

        db.Projects.Add(NewProject());
        await db.SaveChangesAsync();

        var entry = Assert.Single(await db.AuditEntries.ToListAsync());
        Assert.Equal(AuditSource.Plugin, entry.Source);
        Assert.Equal("Auto triage", entry.PluginName);
        Assert.Equal("system", entry.UserId);
    }

    [Fact]
    public async Task An_unattributed_write_is_recorded_as_the_system_not_the_previous_user()
    {
        using var db = NewContext(nameof(An_unattributed_write_is_recorded_as_the_system_not_the_previous_user));
        // No actor set: migrations, seeding, background work.
        db.Projects.Add(NewProject());
        await db.SaveChangesAsync();

        var entry = Assert.Single(await db.AuditEntries.ToListAsync());
        Assert.Equal(AuditSource.System, entry.Source);
        Assert.Equal("system", entry.UserId);
    }

    [Fact]
    public async Task The_audit_log_does_not_audit_itself()
    {
        using var db = NewContext(nameof(The_audit_log_does_not_audit_itself));
        db.AuditActor = AuditActor.User("alice");

        db.Projects.Add(NewProject());
        await db.SaveChangesAsync();

        // Exactly one row: the project. Auditing the audit row would double every write and recurse.
        var entries = await db.AuditEntries.ToListAsync();
        Assert.Single(entries);
        Assert.DoesNotContain(entries, e => e.EntityName == nameof(AuditEntry));
    }

    [Theory]
    [InlineData("PasswordHash")]
    [InlineData("RefreshToken")]
    [InlineData("ClientSecret")]
    [InlineData("ApiKey")]
    [InlineData("credentialJson")]
    public void Sensitive_property_values_are_redacted(string propertyName)
    {
        // An audit log is read by more people than the table it describes. No core entity has a
        // property like this TODAY, which is exactly why the rule needs pinning: the first one
        // added must not leak into the trail.
        Assert.True(AuditWriter.IsSensitive(propertyName));
    }

    [Theory]
    [InlineData("Title")]
    [InlineData("Value")]
    [InlineData("Name")]
    public void Ordinary_property_values_are_recorded(string propertyName)
    {
        Assert.False(AuditWriter.IsSensitive(propertyName));
    }
}
