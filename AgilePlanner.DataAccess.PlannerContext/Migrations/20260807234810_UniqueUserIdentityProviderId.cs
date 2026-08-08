using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AgilePlanner.DataAccess.PlannerContext.Migrations
{
    /// <inheritdoc />
    public partial class UniqueUserIdentityProviderId : Migration
    {
        /// <inheritdoc />
        /// <remarks>
        /// Nothing enforced this before, so a database could in principle hold two rows for one
        /// Keycloak subject — most likely from a hand-made POST to /api/v1/users. If so, this
        /// fails loudly ("could not create unique index ... Key is duplicated") and the upgrade
        /// stops here rather than starting an API that would treat one person as two.
        /// Deliberately not repaired automatically: merging two profiles means deciding which
        /// project memberships, assignments and comments survive, which is a judgement call
        /// rather than a migration. Find them with
        ///   SELECT "IdentityProviderId" FROM "Users" GROUP BY 1 HAVING count(*) > 1;
        /// and reconcile before re-running.
        /// </remarks>
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_Users_IdentityProviderId",
                table: "Users",
                column: "IdentityProviderId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Users_IdentityProviderId",
                table: "Users");
        }
    }
}
