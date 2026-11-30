using Notrelix.Domain.Documents.Blocks;
using Notrelix.Domain.Documents.Pages;
using Notrelix.Infrastructure.Data.Converters;

namespace Notrelix.Infrastructure.Data.Configurations.Documents;

public class BlockConfiguration : IEntityTypeConfiguration<Block>
{
    public void Configure(EntityTypeBuilder<Block> builder)
    {
        builder.ToTable("blocks", DbSchemas.Docs);

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id");

        builder.Property(x => x.AccountId).HasColumnName("account_id").IsRequired();
        builder.Property(x => x.WorkspaceId).HasColumnName("workspace_id").IsRequired();
        builder.Property(x => x.PageId).HasColumnName("page_id").IsRequired();
        builder.Property(x => x.ParentId).HasColumnName("parent_id");
        builder.Property(x => x.Type).HasColumnName("type").HasConversion<string>().IsRequired().HasMaxLength(50);

        builder.OwnsOne(x => x.Content, content =>
        {
            content.Property(c => c.Data).HasColumnName("content").HasColumnType("jsonb").IsRequired();
        });

        // Derived from content by the domain; body search matches it (UC-DCT-G07).
        builder.Property(x => x.SearchText).HasColumnName("search_text").IsRequired().HasDefaultValue(string.Empty);

        builder.OwnsOne(x => x.Properties, props =>
        {
            props.Property(p => p.Data).HasColumnName("properties").HasColumnType("jsonb").IsRequired();
        });

        builder.Property(x => x.Position).HasColumnName("position").HasConversion<FractionalIndexConverter>().HasMaxLength(50).IsRequired();

        builder.Ignore(x => x.IsDeleted);
        builder.Property(x => x.DeletedAt).HasColumnName("deleted_at");
        builder.Property(x => x.DeletedBy).HasColumnName("deleted_by");
        builder.Property(x => x.DeleteReason).HasColumnName("delete_reason");
        builder.Property(x => x.CreatedAt).HasColumnName("created_at");
        builder.Property(x => x.CreatedBy).HasColumnName("created_by");
        builder.Property(x => x.UpdatedAt).HasColumnName("updated_at");
        builder.Property(x => x.UpdatedBy).HasColumnName("updated_by");

        builder.HasOne<Page>()
            .WithMany()
            .HasForeignKey(x => x.PageId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<Block>()
            .WithMany()
            .HasForeignKey(x => x.ParentId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => new { x.PageId, x.Position }).HasFilter("deleted_at IS NULL").HasDatabaseName("idx_blocks_page_position");
        builder.HasIndex(x => x.ParentId).HasFilter("parent_id IS NOT NULL").HasDatabaseName("idx_blocks_parent_id");

        // Body search matches the folded phrase as a regular expression (SearchTextFolding.ToPattern); a trigram
        // index lets Postgres answer it without reading every block. Built CONCURRENTLY by the migration.
        builder.HasIndex(x => x.SearchText)
            .HasMethod("gin")
            .HasOperators("gin_trgm_ops")
            .HasFilter("deleted_at IS NULL")
            .HasDatabaseName("ix_blocks_search_text_trgm");
    }
}
