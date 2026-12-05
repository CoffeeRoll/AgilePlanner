using AgilePlanner.DataAccess.PlannerContext.Entities.Account;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace AgilePlanner.DataAccess.PlannerContext.Data
{
    public class ApplicationDbContext : DbContext, IDataProtectionKeyContext
    {
        /// <summary>
        /// The Data Protection keyring, kept in the database rather than on disk.
        ///
        /// <para>
        /// Without this, ASP.NET writes keys to <c>~/.aspnet/DataProtection-Keys</c> inside the
        /// container and warns that they "may not be persisted outside of the container". That is
        /// harmless while nothing durable is protected - and becomes data loss the moment plugin
        /// secrets are encrypted with it, because an upgrade replaces the container and every
        /// stored secret becomes undecryptable ciphertext. Specs/FrontendPlugins.md calls this a
        /// prerequisite of plugin settings rather than a nicety, which is why it lands first.
        /// </para>
        ///
        /// <para>
        /// The database rather than a volume: the Helm chart can run more than one API replica,
        /// and replicas that cannot read each other's keys fail in the worst possible way - they
        /// work, until a request happens to land on the instance that did not write the value.
        /// </para>
        /// </summary>
        public DbSet<DataProtectionKey> DataProtectionKeys { get; set; }

        /// <summary>
        /// Who is responsible for the changes this context saves. Set once per request (see the
        /// host's audit middleware) and overridden around a plugin's writes, so every
        /// <see cref="AuditEntry"/> is attributed correctly.
        /// </summary>
        /// <remarks>
        /// Defaults to <see cref="AuditActor.System"/>: an un-attributed write is recorded
        /// as the system rather than blamed on whoever was last through here.
        /// </remarks>
        public AuditActor AuditActor { get; set; } = AuditActor.System;

        /// <summary>
        /// Records every mutation as it is saved. This override is the reason the trail is
        /// complete: services and plugins alike already funnel through here, so no caller has to
        /// remember to audit - and none can opt out.
        /// </summary>
        public override async Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            // Snapshot first: original values only exist before the save.
            var pending = AuditWriter.Collect(ChangeTracker, AuditActor);

            var result = await base.SaveChangesAsync(cancellationToken);

            if (pending.Count > 0)
            {
                // Inserts only get their keys from the database, so the rows are completed and
                // written in a second pass.
                AuditWriter.ResolveGeneratedKeys(pending);
                AuditEntries.AddRange(pending.Select(p => p.Row));
                await base.SaveChangesAsync(cancellationToken);
            }

            return result;
        }

        /// <summary>
        /// Synchronous saves are audited the same way; the app uses the async path, but a
        /// gap here would be a hole in the trail.
        /// </summary>
        public override int SaveChanges()
        {
            var pending = AuditWriter.Collect(ChangeTracker, AuditActor);

            var result = base.SaveChanges();

            if (pending.Count > 0)
            {
                AuditWriter.ResolveGeneratedKeys(pending);
                AuditEntries.AddRange(pending.Select(p => p.Row));
                base.SaveChanges();
            }

            return result;
        }

        public DbSet<User> Users { get; set; }

        public DbSet<AuditEntry> AuditEntries { get; set; }

        public DbSet<Card> Cards { get; set; }

        public DbSet<CardTypeDefinition> CardTypeDefinitions { get; set; }

        public DbSet<HierarchyLevel> HierarchyLevels { get; set; }

        /// <summary>
        /// Saved arrangements of the planning page. See PlanningLayout.
        /// </summary>
        public DbSet<PlanningLayout> PlanningLayouts { get; set; }

        public DbSet<PlanningLayoutColumn> PlanningLayoutColumns { get; set; }

        public DbSet<CardTypeAllowedChild> CardTypeAllowedChildren { get; set; }

        public DbSet<ProjectHiddenCardType> ProjectHiddenCardTypes { get; set; }

        public DbSet<Project> Projects { get; set; }

        public DbSet<Board> Boards { get; set; }

        public DbSet<BoardColumn> Columns { get; set; }

        public DbSet<Swimlane> Swimlanes { get; set; }

        public DbSet<Sprint> Sprints { get; set; }

        public DbSet<SprintScopeEvent> SprintScopeEvents { get; set; }

        public DbSet<CardComment> CardComments { get; set; }

        public DbSet<CardChecklistItem> CardChecklistItems { get; set; }

        public DbSet<CardLink> CardLinks { get; set; }

        public DbSet<LinkType> LinkTypes { get; set; }

        public DbSet<Banner> Banners { get; set; }

        public DbSet<WorkflowState> WorkflowStates { get; set; }

        public DbSet<ResourceRef> ResourceRefs { get; set; }

        public DbSet<ResourceLink> ResourceLinks { get; set; }

        public DbSet<Requirement> Requirements { get; set; }

        public DbSet<TestPlan> TestPlans { get; set; }

        public DbSet<TestPlanStep> TestPlanSteps { get; set; }

        public DbSet<TestRun> TestRuns { get; set; }

        public DbSet<TestRunStep> TestRunSteps { get; set; }

        public DbSet<TestStepTemplate> TestStepTemplates { get; set; }

        public DbSet<SystemSetting> SystemSettings { get; set; }
        public DbSet<UserSetting> UserSettings { get; set; }

        /// <summary>
        /// Per-plugin configuration at system and project scope. See PluginSetting.
        /// </summary>
        public DbSet<PluginSetting> PluginSettings { get; set; }

        /// <summary>
        /// Plugin catalogs added from the UI. Deployment-configured ones are not here.
        /// </summary>
        public DbSet<PluginCatalogSource> PluginCatalogSources { get; set; }

        public DbSet<ProjectFavorite> ProjectFavorites { get; set; }

        /// <summary>
        /// The unique index that keeps two cards in one project from sharing a number, by its name
        /// in the database.
        /// </summary>
        public const string CardNumberIndex = "IX_Cards_ProjectId_Number";

        /// <summary>
        /// The same index for each of the other things numbered within a project.
        /// </summary>
        public const string RequirementNumberIndex = "IX_Requirements_ProjectId_Number";
        public const string TestPlanNumberIndex = "IX_TestPlans_ProjectId_Number";
        public const string TestRunNumberIndex = "IX_TestRuns_ProjectId_Number";
        public const string TestStepTemplateNumberIndex = "IX_TestStepTemplates_ProjectId_Number";

        public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
            : base(options)
        {

        }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            // Many-to-many between Project and User, with the user's role on the project
            // carried by the explicit ProjectMember join entity.
            modelBuilder.Entity<Project>()
                .HasMany(p => p.Users)
                .WithMany(u => u.Projects)
                .UsingEntity<ProjectMember>(
                    j => j.HasOne(m => m.User).WithMany().HasForeignKey(m => m.UserId),
                    j => j.HasOne(m => m.Project).WithMany().HasForeignKey(m => m.ProjectId),
                    j => j.HasKey(m => new { m.ProjectId, m.UserId }));

            // A user stars a project at most once. Cascading from both sides keeps the table
            // self-cleaning: deleting a project or a user takes their stars with it.
            modelBuilder.Entity<ProjectFavorite>(b =>
            {
                b.HasKey(f => new { f.ProjectId, f.UserId });
                b.HasOne(f => f.Project).WithMany().HasForeignKey(f => f.ProjectId)
                    .OnDelete(DeleteBehavior.Cascade);
                b.HasOne(f => f.User).WithMany().HasForeignKey(f => f.UserId)
                    .OnDelete(DeleteBehavior.Cascade);
                // The dashboard reads one user's stars at a time.
                b.HasIndex(f => f.UserId);
            });

            // A banner's segments live in one JSON column rather than a child table. They are
            // only ever read and written with the banner that owns them, never queried across
            // banners, so a table would buy a join and an ordering column for nothing.
            modelBuilder.Entity<Banner>(b =>
            {
                b.OwnsMany(x => x.Segments, s => s.ToJson());
                // The strip is read in one query on every page load, filtered to the active
                // banners of one scope and ordered for display.
                b.HasIndex(x => new { x.ProjectId, x.IsActive, x.SortOrder });
                // Deleting a project takes its banners with it. A notice scoped to something that
                // no longer exists could never be shown and could never be found to remove.
                b.HasOne(x => x.Project).WithMany().HasForeignKey(x => x.ProjectId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            // Reference graph: nodes are deduplicated per project by canonical URI, and edges
            // are unique per (source, target, relation) so re-attaching is idempotent.
            modelBuilder.Entity<ResourceRef>()
                .HasIndex(r => new { r.ProjectId, r.Uri })
                .IsUnique();

            modelBuilder.Entity<ResourceLink>()
                .HasIndex(l => new { l.SourceRefId, l.TargetRefId, l.Relation })
                .IsUnique();
            modelBuilder.Entity<ResourceLink>()
                .HasIndex(l => l.TargetRefId);

            // Each is numbered within its project (REQ-7, TST-3, RUN-12, SET-2), and the number
            // is how people refer to it, so it names one row. NumberedInsert gives out the numbers;
            // these refuse a duplicate from anything else.
            modelBuilder.Entity<Requirement>()
                .HasIndex(r => new { r.ProjectId, r.Number })
                .IsUnique()
                .HasDatabaseName(RequirementNumberIndex);
            modelBuilder.Entity<TestPlan>()
                .HasIndex(t => new { t.ProjectId, t.Number })
                .IsUnique()
                .HasDatabaseName(TestPlanNumberIndex);
            modelBuilder.Entity<TestRun>()
                .HasIndex(r => new { r.ProjectId, r.Number })
                .IsUnique()
                .HasDatabaseName(TestRunNumberIndex);
            modelBuilder.Entity<TestStepTemplate>()
                .HasIndex(t => new { t.ProjectId, t.Number })
                .IsUnique()
                .HasDatabaseName(TestStepTemplateNumberIndex);

            modelBuilder.Entity<SystemSetting>()
                .HasIndex(s => s.Key)
                .IsUnique();

            // One value per user and key. Cascades with the user, because a preference with no owner
            // is not data anybody can see, change or be affected by.
            modelBuilder.Entity<UserSetting>()
                .HasIndex(s => new { s.UserId, s.Key })
                .IsUnique();
            modelBuilder.Entity<UserSetting>()
                .HasOne(s => s.User)
                .WithMany()
                .HasForeignKey(s => s.UserId)
                .OnDelete(DeleteBehavior.Cascade);

            // One value per plugin, key and scope. ProjectId null is the system-wide row, which
            // Postgres treats as distinct from every other null - so this constraint does NOT stop
            // a second system row for the same key, and the filtered index below is what does.
            modelBuilder.Entity<PluginSetting>()
                .HasIndex(s => new { s.PluginName, s.ProjectId, s.Key })
                .IsUnique();
            // Adding the same catalog twice would list every plugin in it twice.
            modelBuilder.Entity<PluginCatalogSource>()
                .HasIndex(c => c.Url)
                .IsUnique();

            modelBuilder.Entity<PluginSetting>()
                .HasIndex(s => new { s.PluginName, s.Key })
                .IsUnique()
                .HasFilter("\"ProjectId\" IS NULL");

            // The identity provider's subject is a user's real identity here; the Guid primary
            // key is ours. Unique because a second row for one Keycloak account would be a
            // second person as far as the app is concerned, splitting their memberships and
            // assignments - and because it is what makes first-sign-in provisioning safe: two
            // simultaneous requests from a new user both try to insert, and the loser is
            // rejected by the database rather than quietly duplicating them.
            modelBuilder.Entity<User>()
                .HasIndex(u => u.IdentityProviderId)
                .IsUnique();

            // A card's type is a FK to its definition. No cascade: a type row is undeletable while
            // any card references it (the CRUD delete guard mirrors this at the service level).
            modelBuilder.Entity<Card>()
                .HasOne<CardTypeDefinition>()
                .WithMany()
                .HasForeignKey(c => c.CardTypeId)
                .OnDelete(DeleteBehavior.Restrict);

            // Custom types are looked up per project (built-ins have a null ProjectId).
            modelBuilder.Entity<CardTypeDefinition>()
                .HasIndex(t => t.ProjectId);

            // A type sits on a level, which cannot be removed while one does. A rank names one
            // place in the ladder, so two levels cannot share it.
            modelBuilder.Entity<CardTypeDefinition>()
                .HasOne<HierarchyLevel>()
                .WithMany()
                .HasForeignKey(t => t.LevelId)
                .OnDelete(DeleteBehavior.Restrict);
            modelBuilder.Entity<HierarchyLevel>()
                .HasIndex(l => l.Rank)
                .IsUnique();

            // A layout belongs to its owner, and a shared one to its project too; either going takes
            // it. A level column goes with its level.
            modelBuilder.Entity<PlanningLayout>(b =>
            {
                b.Property(l => l.Name).HasMaxLength(PlanningLayout.NameMaxLength);
                b.HasOne<User>().WithMany().HasForeignKey(l => l.OwnerUserId).OnDelete(DeleteBehavior.Cascade);
                b.HasOne<Project>().WithMany().HasForeignKey(l => l.ProjectId).OnDelete(DeleteBehavior.Cascade);
                b.HasMany(l => l.Columns).WithOne().HasForeignKey(c => c.LayoutId).OnDelete(DeleteBehavior.Cascade);
                b.HasIndex(l => l.OwnerUserId);
                b.HasIndex(l => l.ProjectId);
            });
            modelBuilder.Entity<PlanningLayoutColumn>(b =>
            {
                b.Property(c => c.Kind).HasMaxLength(16);
                b.HasOne<HierarchyLevel>().WithMany().HasForeignKey(c => c.LevelId).OnDelete(DeleteBehavior.Cascade);
            });

            // A project's hidden types go with the project or the type.
            modelBuilder.Entity<ProjectHiddenCardType>(b =>
            {
                b.HasKey(h => new { h.ProjectId, h.CardTypeId });
                b.HasOne<Project>().WithMany().HasForeignKey(h => h.ProjectId).OnDelete(DeleteBehavior.Cascade);
                b.HasOne<CardTypeDefinition>().WithMany().HasForeignKey(h => h.CardTypeId).OnDelete(DeleteBehavior.Cascade);
            });

            // What a container may hold goes with either type.
            modelBuilder.Entity<CardTypeAllowedChild>(b =>
            {
                b.HasKey(a => new { a.ParentTypeId, a.ChildTypeId });
                b.HasOne<CardTypeDefinition>().WithMany().HasForeignKey(a => a.ParentTypeId).OnDelete(DeleteBehavior.Cascade);
                b.HasOne<CardTypeDefinition>().WithMany().HasForeignKey(a => a.ChildTypeId).OnDelete(DeleteBehavior.Cascade);
            });

            ConfigureLookupIndexes(modelBuilder);
            ConfigureReferences(modelBuilder);

            // A card's version is the row's xmin, a column every PostgreSQL table already has.
            // Read with the card and after each write. Deliberately not a concurrency token:
            // that would make every save of a card conditional on it, and a roll-up or a drag
            // that only meets another write in passing would be refused. The one write that
            // does depend on it, the editor's save, checks it itself
            // (CardRepository.ClaimVersionAsync).
            modelBuilder.Entity<Card>()
                .Property(c => c.Version)
                .HasColumnName("xmin")
                .HasColumnType("xid")
                .ValueGeneratedOnAddOrUpdate();
        }

        /// <summary>
        /// A foreign key for each row a card names by id, and for what belongs to a project or a
        /// board.
        /// </summary>
        /// <remarks>
        /// These relations are plain id columns with no navigation property, so EF Core creates no
        /// constraint for them, and nothing stopped a row naming one that was not there. What
        /// happens when the named row is removed depends on how it is removed:
        ///
        /// <list type="bullet">
        /// <item>
        /// Projects, boards and sprints are archived, never removed, so the row is always there.
        /// Restrict says so: removing one outright while something names it is refused.
        /// </item>
        /// <item>
        /// Columns and lanes are removed outright, and a card can be (when its project does not
        /// archive). Whatever named the removed row stops naming anything, which every reader
        /// already handles as a card with no column, no lane or no parent.
        /// </item>
        /// </list>
        /// </remarks>
        private static void ConfigureReferences(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<Card>(b =>
            {
                b.HasOne<Project>().WithMany().HasForeignKey(c => c.ProjectId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne<Board>().WithMany().HasForeignKey(c => c.BoardId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne<Sprint>().WithMany().HasForeignKey(c => c.SprintId).OnDelete(DeleteBehavior.Restrict);

                b.HasOne<BoardColumn>().WithMany().HasForeignKey(c => c.ColumnId).OnDelete(DeleteBehavior.SetNull);
                b.HasOne<Swimlane>().WithMany().HasForeignKey(c => c.SwimlaneId).OnDelete(DeleteBehavior.SetNull);

                // The card's container.
                b.HasOne<Card>().WithMany().HasForeignKey(c => c.ParentId).OnDelete(DeleteBehavior.SetNull);
            });

            // A checklist item belongs to its card, so it goes when the card is removed outright.
            // Archiving a card is not removing it: the checklist stays for a restore.
            modelBuilder.Entity<CardChecklistItem>(b =>
            {
                b.HasOne<Card>().WithMany().HasForeignKey(i => i.CardId).OnDelete(DeleteBehavior.Cascade);
                b.Property(i => i.Title).HasMaxLength(CardChecklistItem.TitleMaxLength);
            });

            modelBuilder.Entity<Sprint>()
                .HasOne<Project>().WithMany().HasForeignKey(s => s.ProjectId).OnDelete(DeleteBehavior.Restrict);
            modelBuilder.Entity<BoardColumn>()
                .HasOne<Board>().WithMany().HasForeignKey(c => c.BoardId).OnDelete(DeleteBehavior.Restrict);
            modelBuilder.Entity<Swimlane>()
                .HasOne<Board>().WithMany().HasForeignKey(s => s.BoardId).OnDelete(DeleteBehavior.Restrict);
        }

        /// <summary>
        /// An index for each way rows are looked up by another row's id.
        /// </summary>
        /// <remarks>
        /// Most relations here are plain id columns with no navigation property, so EF Core creates
        /// neither a constraint nor an index for them. Without these, every lookup below reads its
        /// whole table. Each one is named for the query it serves.
        /// </remarks>
        private static void ConfigureLookupIndexes(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<Card>(b =>
            {
                // A project's cards, which is where most queries start, and one card by its ref
                // (AGP-42). Unique, because a ref names one card. NumberedInsert gives out the
                // numbers, one request at a time per project; this refuses a duplicate from
                // anything else.
                b.HasIndex(c => new { c.ProjectId, c.Number }).IsUnique().HasDatabaseName(CardNumberIndex);

                // The cards of one sprint, and the cards in one container.
                b.HasIndex(c => c.SprintId);
                b.HasIndex(c => c.ParentId);

                // A board's cards, and one cell of it (a column, or a column and a lane).
                b.HasIndex(c => c.BoardId);
                b.HasIndex(c => new { c.ColumnId, c.SwimlaneId });

                // "Assigned to me", across projects.
                b.HasIndex(c => c.AssignedUserId);

                // A project's cards in the order they were dragged into, and the card next to
                // another in that order, which is what placing a dropped card asks for.
                b.HasIndex(c => new { c.ProjectId, c.SortOrder });
            });

            // A card's comments, and the comment counts for a page of cards.
            modelBuilder.Entity<CardComment>().HasIndex(c => c.CardId);

            // A card's checklist in order, and the done/total counts for a page of cards.
            modelBuilder.Entity<CardChecklistItem>().HasIndex(i => new { i.CardId, i.Position });

            // A card's links, whichever end it is on.
            modelBuilder.Entity<CardLink>().HasIndex(l => l.SourceCardId);
            modelBuilder.Entity<CardLink>().HasIndex(l => l.TargetCardId);

            // A project's sprints, and a sprint's scope changes.
            modelBuilder.Entity<Sprint>().HasIndex(s => s.ProjectId);
            modelBuilder.Entity<SprintScopeEvent>().HasIndex(e => e.SprintId);

            // A board's columns and lanes.
            modelBuilder.Entity<BoardColumn>().HasIndex(c => c.BoardId);
            modelBuilder.Entity<Swimlane>().HasIndex(s => s.BoardId);

            // The workflow states of one card type in one project.
            modelBuilder.Entity<WorkflowState>().HasIndex(s => new { s.ProjectId, s.CardTypeId });

            // The audit trail is read one entity at a time, and it gains a row for every change to
            // every entity, so it is the table that most needs this.
            modelBuilder.Entity<AuditEntry>().HasIndex(a => new { a.EntityName, a.EntityId });
        }
    }
}
