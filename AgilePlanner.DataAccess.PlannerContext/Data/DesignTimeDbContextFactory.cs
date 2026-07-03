using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace AgilePlanner.DataAccess.PlannerContext.Data
{
    /// <summary>
    /// Lets the EF Core CLI (dotnet ef migrations add / database update) construct the
    /// context at design time without booting the full Aspire host. The connection string
    /// is a placeholder — it is only used to build the model, never to connect.
    /// </summary>
    public class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<ApplicationDbContext>
    {
        public ApplicationDbContext CreateDbContext(string[] args)
        {
            var options = new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseNpgsql("Host=localhost;Database=agileplanner;Username=postgres;Password=postgres")
                .Options;

            return new ApplicationDbContext(options);
        }
    }
}
