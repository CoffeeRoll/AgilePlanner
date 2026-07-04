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

        public DbSet<Project> Projects { get; set; }

        public DbSet<Board> Boards { get; set; }

        public DbSet<BoardColumn> Columns { get; set; }

        public DbSet<Swimlane> Swimlanes { get; set; }

        public DbSet<Sprint> Sprints { get; set; }

        public DbSet<CardComment> CardComments { get; set; }

        public DbSet<CardLink> CardLinks { get; set; }

        public DbSet<LinkType> LinkTypes { get; set; }

        public DbSet<PokerVote> PokerVotes { get; set; }

        public DbSet<WorkflowState> WorkflowStates { get; set; }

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
        }
    }
}
