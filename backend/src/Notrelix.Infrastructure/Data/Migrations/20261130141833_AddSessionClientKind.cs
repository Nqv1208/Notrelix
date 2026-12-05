#nullable disable

namespace Notrelix.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddSessionClientKind : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "client_kind",
                schema: "identity",
                table: "user_sessions",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "web");

            migrationBuilder.AddColumn<string>(
                name: "device_name",
                schema: "identity",
                table: "user_sessions",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "client_kind",
                schema: "identity",
                table: "user_sessions");

            migrationBuilder.DropColumn(
                name: "device_name",
                schema: "identity",
                table: "user_sessions");
        }
    }
}
