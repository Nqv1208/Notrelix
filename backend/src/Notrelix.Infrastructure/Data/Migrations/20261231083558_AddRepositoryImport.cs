#nullable disable

namespace Notrelix.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddRepositoryImport : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "import_error",
                schema: "integration",
                table: "repository_links",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "import_finished_at",
                schema: "integration",
                table: "repository_links",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "import_page",
                schema: "integration",
                table: "repository_links",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "imported_count",
                schema: "integration",
                table: "repository_links",
                type: "integer",
                nullable: false,
                defaultValue: 0);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "import_error",
                schema: "integration",
                table: "repository_links");

            migrationBuilder.DropColumn(
                name: "import_finished_at",
                schema: "integration",
                table: "repository_links");

            migrationBuilder.DropColumn(
                name: "import_page",
                schema: "integration",
                table: "repository_links");

            migrationBuilder.DropColumn(
                name: "imported_count",
                schema: "integration",
                table: "repository_links");
        }
    }
}
