#nullable disable

namespace Notrelix.Infrastructure.Data.Migrations
{
    /// <summary>
    /// The activity reports count the comments, the mentions and the page history entries of one workspace over at most 26 weeks.
    /// Comments and mentions had no index by workspace at all, so a report scanned the rows of every workspace; page history had
    /// one without the time, so a report read the workspace's whole history.
    /// Additive; nothing to backfill or contract. Built CONCURRENTLY (outside the migration transaction) so commenting and page
    /// saves are not blocked while the tables are indexed.
    /// </summary>
    public partial class AddActivityReportIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                "CREATE INDEX CONCURRENTLY IF NOT EXISTS ix_comments_workspace_created_at " +
                "ON collab.comments (workspace_id, created_at) WHERE deleted_at IS NULL;",
                suppressTransaction: true);

            migrationBuilder.Sql(
                "CREATE INDEX CONCURRENTLY IF NOT EXISTS ix_mentions_workspace_created_at " +
                "ON collab.mentions (workspace_id, created_at);",
                suppressTransaction: true);

            migrationBuilder.Sql(
                "CREATE INDEX CONCURRENTLY IF NOT EXISTS ix_document_versions_workspace_created_at " +
                "ON docs.document_versions (workspace_id, created_at) INCLUDE (page_id);",
                suppressTransaction: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP INDEX CONCURRENTLY IF EXISTS docs.ix_document_versions_workspace_created_at;", suppressTransaction: true);
            migrationBuilder.Sql("DROP INDEX CONCURRENTLY IF EXISTS collab.ix_mentions_workspace_created_at;", suppressTransaction: true);
            migrationBuilder.Sql("DROP INDEX CONCURRENTLY IF EXISTS collab.ix_comments_workspace_created_at;", suppressTransaction: true);
        }
    }
}
