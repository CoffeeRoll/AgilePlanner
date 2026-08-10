using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace AgilePlanner.DataAccess.PlannerContext.Migrations
{
    /// <inheritdoc />
    public partial class PersistDataProtectionKeys : Migration
    {
        /// <inheritdoc />
        /// <remarks>
        /// Moves the ASP.NET Data Protection keyring off the container filesystem and into the
        /// database. Nothing durable is encrypted yet, so this migration changes no behaviour
        /// today - it is a prerequisite of plugin settings (Specs/FrontendPlugins.md), which store
        /// secrets, and it has to land BEFORE the first secret rather than with it: keys written
        /// to the old location do not move themselves, so anything encrypted first would become
        /// undecryptable at the next deployment.
        ///
        /// Applying it early also means the keyring is already shared by the time a second API
        /// replica exists, which is the failure worth avoiding - replicas with separate keyrings
        /// work fine until a request lands on the one that did not write the value.
        /// </remarks>
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "DataProtectionKeys",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    FriendlyName = table.Column<string>(type: "text", nullable: true),
                    Xml = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DataProtectionKeys", x => x.Id);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "DataProtectionKeys");
        }
    }
}
