#nullable disable

namespace Notrelix.Infrastructure.Data.Migrations
{
    /// <summary>UC-AUT-B05: the scheduled occurrence an execution belongs to, so the rate limit counts an occurrence once.</summary>
    [DbContext(typeof(ApplicationDbContext))]
    [Migration("20261208120000_AddAutomationScheduledOccurrence")]
    public partial class AddAutomationScheduledOccurrence : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "scheduled_occurrence_id",
                schema: "automation",
                table: "automation_executions",
                type: "uuid",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "scheduled_occurrence_id",
                schema: "automation",
                table: "automation_executions");
        }
    }
}
