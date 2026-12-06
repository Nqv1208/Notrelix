using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Notrelix.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddPageLiveCollabStorage : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "edit_mode",
                schema: "docs",
                table: "pages",
                type: "character varying(50)",
                maxLength: 50,
                nullable: false,
                defaultValue: "Classic");

            migrationBuilder.CreateTable(
                name: "page_collab_state",
                schema: "docs",
                columns: table => new
                {
                    page_id = table.Column<Guid>(type: "uuid", nullable: false),
                    account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    workspace_id = table.Column<Guid>(type: "uuid", nullable: false),
                    epoch = table.Column<int>(type: "integer", nullable: false),
                    snapshot = table.Column<byte[]>(type: "bytea", nullable: true),
                    snapshot_seq = table.Column<long>(type: "bigint", nullable: false, defaultValue: 0L),
                    last_seq = table.Column<long>(type: "bigint", nullable: false, defaultValue: 0L),
                    last_projected_seq = table.Column<long>(type: "bigint", nullable: false, defaultValue: 0L),
                    state_bytes = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                    schema_version = table.Column<int>(type: "integer", nullable: false),
                    health = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    seeded_from_version = table.Column<long>(type: "bigint", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_page_collab_state", x => x.page_id);
                    table.ForeignKey(
                        name: "fk_page_collab_state_pages_page_id",
                        column: x => x.page_id,
                        principalSchema: "docs",
                        principalTable: "pages",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "page_collab_update",
                schema: "docs",
                columns: table => new
                {
                    page_id = table.Column<Guid>(type: "uuid", nullable: false),
                    epoch = table.Column<int>(type: "integer", nullable: false),
                    seq = table.Column<long>(type: "bigint", nullable: false),
                    account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    workspace_id = table.Column<Guid>(type: "uuid", nullable: false),
                    update = table.Column<byte[]>(type: "bytea", nullable: false),
                    actor_user_ids = table.Column<Guid[]>(type: "uuid[]", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_page_collab_update", x => new { x.page_id, x.epoch, x.seq });
                    table.ForeignKey(
                        name: "fk_page_collab_update_page_collab_state_page_id",
                        column: x => x.page_id,
                        principalSchema: "docs",
                        principalTable: "page_collab_state",
                        principalColumn: "page_id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "idx_page_collab_state_workspace_id",
                schema: "docs",
                table: "page_collab_state",
                column: "workspace_id");

            migrationBuilder.CreateIndex(
                name: "idx_page_collab_update_workspace_id",
                schema: "docs",
                table: "page_collab_update",
                column: "workspace_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "page_collab_update",
                schema: "docs");

            migrationBuilder.DropTable(
                name: "page_collab_state",
                schema: "docs");

            migrationBuilder.DropColumn(
                name: "edit_mode",
                schema: "docs",
                table: "pages");
        }
    }
}
