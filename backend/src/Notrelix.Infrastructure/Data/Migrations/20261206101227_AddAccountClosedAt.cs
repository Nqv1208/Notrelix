#nullable disable

namespace Notrelix.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddAccountClosedAt : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "closed_at",
                schema: "account",
                table: "accounts",
                type: "timestamp with time zone",
                nullable: true);

            // An Account closed before this column existed counts its reopen window from its last write, as before.
            migrationBuilder.Sql("UPDATE account.accounts SET closed_at = updated_at WHERE status = 'Closed' AND closed_at IS NULL;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "closed_at",
                schema: "account",
                table: "accounts");
        }
    }
}
