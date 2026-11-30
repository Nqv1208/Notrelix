#nullable disable

namespace Notrelix.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddCommentContentSearchIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // The text of the jsonb string, which comment search matches (UC-COL-G16). Built CONCURRENTLY (outside the migration transaction) so comment writes are not blocked while collab.comments is indexed.
            migrationBuilder.Sql(
                "CREATE INDEX CONCURRENTLY IF NOT EXISTS ix_comments_content_trgm " +
                "ON collab.comments USING gin ((content #>> '{}') gin_trgm_ops) WHERE deleted_at IS NULL;",
                suppressTransaction: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP INDEX CONCURRENTLY IF EXISTS collab.ix_comments_content_trgm;", suppressTransaction: true);
        }
    }
}
