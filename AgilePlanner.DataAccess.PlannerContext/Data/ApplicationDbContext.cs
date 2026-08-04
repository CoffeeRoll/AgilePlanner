using AgilePlanner.DataAccess.PlannerContext.Entities.Account;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using Microsoft.EntityFrameworkCore;

namespace AgilePlanner.DataAccess.PlannerContext.Data
{
    public class ApplicationDbContext : DbContext
    {
        public DbSet<User> Users { get; set; }

        public DbSet<AuditEntry> AuditEntries { get; set; }

        public DbSet<Card> Cards { get; set; }

        public DbSet<CardTypeDefinition> CardTypeDefinitions { get; set; }

        public DbSet<Project> Projects { get; set; }

        public DbSet<Board> Boards { get; set; }

        public DbSet<BoardColumn> Columns { get; set; }

        public DbSet<Swimlane> Swimlanes { get; set; }

        public DbSet<Sprint> Sprints { get; set; }

        public DbSet<SprintScopeEvent> SprintScopeEvents { get; set; }

        public DbSet<CardComment> CardComments { get; set; }

        public DbSet<CardLink> CardLinks { get; set; }

        public DbSet<LinkType> LinkTypes { get; set; }

        public DbSet<PokerVote> PokerVotes { get; set; }

        public DbSet<WorkflowState> WorkflowStates { get; set; }

        public DbSet<ResourceRef> ResourceRefs { get; set; }

        public DbSet<ResourceLink> ResourceLinks { get; set; }

        public DbSet<Requirement> Requirements { get; set; }

        public DbSet<Pipeline> Pipelines { get; set; }

        public DbSet<PipelineStageTemplate> PipelineStageTemplates { get; set; }

        public DbSet<PokerSession> PokerSessions { get; set; }

        public DbSet<TestPlan> TestPlans { get; set; }

        public DbSet<TestPlanStep> TestPlanSteps { get; set; }

        public DbSet<TestRun> TestRuns { get; set; }

        public DbSet<TestRunStep> TestRunSteps { get; set; }

        public DbSet<TestStepTemplate> TestStepTemplates { get; set; }

        public DbSet<SystemSetting> SystemSettings { get; set; }

        public DbSet<ProjectFavorite> ProjectFavorites { get; set; }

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

            // Requirement numbers are a per-project sequence ("REQ-7").
            modelBuilder.Entity<Requirement>()
                .HasIndex(r => new { r.ProjectId, r.Number })
                .IsUnique();

            // Pipeline numbers are a per-project sequence ("PL-3").
            modelBuilder.Entity<Pipeline>()
                .HasIndex(p => new { p.ProjectId, p.Number })
                .IsUnique();

            // Stage-library numbers are a per-project sequence ("ST-2").
            modelBuilder.Entity<PipelineStageTemplate>()
                .HasIndex(t => new { t.ProjectId, t.Number })
                .IsUnique();

            modelBuilder.Entity<SystemSetting>()
                .HasIndex(s => s.Key)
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
        }
    }
}
