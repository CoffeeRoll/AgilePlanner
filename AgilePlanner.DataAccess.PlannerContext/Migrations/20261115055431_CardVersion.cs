using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AgilePlanner.DataAccess.PlannerContext.Migrations
{
    /// <summary>
    /// Records that a card's version is read from <c>xmin</c>, and changes nothing in the
    /// database.
    /// </summary>
    /// <remarks>
    /// <c>xmin</c> is a column every PostgreSQL table already has: the transaction that last
    /// wrote the row. The model now maps a card's version to it, and this migration exists so
    /// that the model snapshot beside it says so. There is no column to add, and none to drop on
    /// the way back. The generated version of this migration tried to add one.
    /// </remarks>
    public partial class CardVersion : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
        }
    }
}
