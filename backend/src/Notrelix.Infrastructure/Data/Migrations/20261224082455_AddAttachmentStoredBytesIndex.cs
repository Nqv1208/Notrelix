#nullable disable

namespace Notrelix.Infrastructure.Data.Migrations
{
    /// <summary>
    /// Every upload sums the bytes the account stores to hold them against its plan. The attachments had no index by account, so
    /// that sum read the rows of every account. The index holds only stored files whose object is not erased yet, and the size
    /// itself, so the sum reads the index and not the table.
    /// It is raw SQL because the size is a column of an owned type, which EF Core cannot name in INCLUDE.
    /// Additive; nothing to backfill or contract. Built CONCURRENTLY (outside the migration transaction) so uploads are not
    /// blocked while the table is indexed.
    /// </summary>
    public partial class AddAttachmentStoredBytesIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                "CREATE INDEX CONCURRENTLY IF NOT EXISTS ix_attachments_account_stored_bytes " +
                "ON collab.attachments (account_id) INCLUDE (file_size) WHERE storage_key IS NOT NULL AND purged_at IS NULL;",
                suppressTransaction: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP INDEX CONCURRENTLY IF EXISTS collab.ix_attachments_account_stored_bytes;", suppressTransaction: true);
        }
    }
}
