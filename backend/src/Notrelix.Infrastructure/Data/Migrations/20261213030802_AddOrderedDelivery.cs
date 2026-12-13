#nullable disable

namespace Notrelix.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddOrderedDelivery : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "consumer_stream_cursors",
                schema: "messaging",
                columns: table => new
                {
                    consumer_name = table.Column<string>(type: "character varying(240)", maxLength: 240, nullable: false),
                    stream_key = table.Column<string>(type: "character varying(320)", maxLength: 320, nullable: false),
                    last_version = table.Column<long>(type: "bigint", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_consumer_stream_cursors", x => new { x.consumer_name, x.stream_key });
                });

            migrationBuilder.CreateTable(
                name: "parked_events",
                schema: "messaging",
                columns: table => new
                {
                    consumer_name = table.Column<string>(type: "character varying(240)", maxLength: 240, nullable: false),
                    stream_key = table.Column<string>(type: "character varying(320)", maxLength: 320, nullable: false),
                    stream_version = table.Column<long>(type: "bigint", nullable: false),
                    event_id = table.Column<Guid>(type: "uuid", nullable: false),
                    message_name = table.Column<string>(type: "character varying(240)", maxLength: 240, nullable: false),
                    schema_version = table.Column<int>(type: "integer", nullable: false),
                    workspace_id = table.Column<Guid>(type: "uuid", nullable: true),
                    payload_json = table.Column<string>(type: "jsonb", nullable: false),
                    status = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false, defaultValue: "Parked"),
                    dead_letter_reason = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    parked_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    dead_lettered_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_parked_events", x => new { x.consumer_name, x.stream_key, x.stream_version });
                });

            migrationBuilder.CreateTable(
                name: "stream_sequences",
                schema: "messaging",
                columns: table => new
                {
                    stream_key = table.Column<string>(type: "character varying(320)", maxLength: 320, nullable: false),
                    account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    workspace_id = table.Column<Guid>(type: "uuid", nullable: false),
                    last_version = table.Column<long>(type: "bigint", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_stream_sequences", x => x.stream_key);
                });

            migrationBuilder.CreateIndex(
                name: "ix_parked_events_parked_at",
                schema: "messaging",
                table: "parked_events",
                column: "parked_at",
                filter: "\"status\" = 'Parked'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "consumer_stream_cursors",
                schema: "messaging");

            migrationBuilder.DropTable(
                name: "parked_events",
                schema: "messaging");

            migrationBuilder.DropTable(
                name: "stream_sequences",
                schema: "messaging");
        }
    }
}
