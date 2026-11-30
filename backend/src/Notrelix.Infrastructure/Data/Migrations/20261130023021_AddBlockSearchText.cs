#nullable disable

namespace Notrelix.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddBlockSearchText : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "search_text",
                schema: "docs",
                table: "blocks",
                type: "text",
                nullable: false,
                defaultValue: "");

            // Existing blocks: every text of the content in order, task tokens left out, white space collapsed. The domain
            // (BlockSearchText) also parts groups such as table cells with a space; a block reads that way once edited.
            migrationBuilder.Sql(
                "UPDATE docs.blocks b SET search_text = btrim(regexp_replace(regexp_replace(" +
                "coalesce((SELECT string_agg(t #>> '{}', '') FROM jsonb_path_query(b.content, 'strict $.**.text') AS t " +
                "WHERE jsonb_typeof(t) = 'string'), ''), " +
                "'\\[\\[task:[^\\]\\s]+\\]\\]', ' ', 'g'), '\\s+', ' ', 'g'));");

            // Built CONCURRENTLY (outside the migration transaction) so block writes are not blocked while docs.blocks is indexed.
            migrationBuilder.Sql(
                "CREATE INDEX CONCURRENTLY IF NOT EXISTS ix_blocks_search_text_trgm " +
                "ON docs.blocks USING gin (search_text gin_trgm_ops) WHERE deleted_at IS NULL;",
                suppressTransaction: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP INDEX CONCURRENTLY IF EXISTS docs.ix_blocks_search_text_trgm;", suppressTransaction: true);

            migrationBuilder.DropColumn(
                name: "search_text",
                schema: "docs",
                table: "blocks");
        }
    }
}
