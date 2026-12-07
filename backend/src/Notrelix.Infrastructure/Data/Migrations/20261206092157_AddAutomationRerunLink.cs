#nullable disable

namespace Notrelix.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddAutomationRerunLink : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "rerun_of_execution_id",
                schema: "automation",
                table: "automation_executions",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "rerun_step_index",
                schema: "automation",
                table: "automation_executions",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "trigger_actor_user_id",
                schema: "automation",
                table: "automation_executions",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "trigger_item_id",
                schema: "automation",
                table: "automation_executions",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "idx_automation_executions_rerun_of",
                schema: "automation",
                table: "automation_executions",
                column: "rerun_of_execution_id",
                filter: "rerun_of_execution_id IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "idx_automation_executions_rerun_of",
                schema: "automation",
                table: "automation_executions");

            migrationBuilder.DropColumn(
                name: "rerun_of_execution_id",
                schema: "automation",
                table: "automation_executions");

            migrationBuilder.DropColumn(
                name: "rerun_step_index",
                schema: "automation",
                table: "automation_executions");

            migrationBuilder.DropColumn(
                name: "trigger_actor_user_id",
                schema: "automation",
                table: "automation_executions");

            migrationBuilder.DropColumn(
                name: "trigger_item_id",
                schema: "automation",
                table: "automation_executions");
        }
    }
}
