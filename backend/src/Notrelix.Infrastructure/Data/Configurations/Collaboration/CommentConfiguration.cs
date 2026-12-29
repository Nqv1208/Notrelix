using Notrelix.Domain.Collaboration.Comments;

using Notrelix.Infrastructure.Data.Converters;

namespace Notrelix.Infrastructure.Data.Configurations.Collaboration;

public class CommentConfiguration : IEntityTypeConfiguration<Comment>
{
    public void Configure(EntityTypeBuilder<Comment> builder)
    {
        builder.ToTable("comments", DbSchemas.Collab);

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id");

        builder.Property(x => x.AccountId).HasColumnName("account_id").IsRequired();
        builder.Property(x => x.WorkspaceId).HasColumnName("workspace_id").IsRequired();
        builder.Property(x => x.ParentId).HasColumnName("parent_id");
        builder.Property(x => x.Content)
            .HasColumnName("content")
            .HasColumnType("jsonb")
            .IsRequired()
            .HasConversion(
                v => System.Text.Json.JsonSerializer.Serialize(v, (System.Text.Json.JsonSerializerOptions?)null),
                v => System.Text.Json.JsonSerializer.Deserialize<string>(v, (System.Text.Json.JsonSerializerOptions?)null) ?? string.Empty);
        builder.Property(x => x.CommentStatus).HasColumnName("status").HasConversion<string>().IsRequired().HasMaxLength(50);

        builder.OwnsOne(x => x.Target, target =>
        {
            target.Property(t => t.Kind).HasColumnName("resource_type").HasConversion<ResourceKindConverter>().IsRequired().HasMaxLength(128);
            target.Property(t => t.ResourceId).HasColumnName("resource_id").IsRequired();
            target.Property(t => t.WorkspaceId).HasColumnName("target_workspace_id");
            target.HasIndex(t => new { t.Kind, t.ResourceId }).HasDatabaseName("idx_comments_resource");
        });

        builder.OwnsOne(x => x.Anchor, anchor =>
        {
            anchor.Property(a => a.Selector).HasColumnName("anchor_selector").HasMaxLength(256);
            anchor.Property(a => a.Offset).HasColumnName("anchor_offset");
            anchor.Property(a => a.BlockId).HasColumnName("anchor_block_id");
            anchor.Property(a => a.Quote).HasColumnName("anchor_quote").HasMaxLength(CommentAnchor.MaxQuoteLength);
            anchor.Property(a => a.StartOffset).HasColumnName("anchor_start");
            anchor.Property(a => a.EndOffset).HasColumnName("anchor_end");
        });

        builder.Ignore(x => x.IsDeleted);
        builder.Property(x => x.DeletedAt).HasColumnName("deleted_at");
        builder.Property(x => x.DeletedBy).HasColumnName("deleted_by");
        builder.Property(x => x.DeleteReason).HasColumnName("delete_reason");
        builder.Property(x => x.CreatedAt).HasColumnName("created_at");
        builder.Property(x => x.CreatedBy).HasColumnName("created_by");
        builder.Property(x => x.UpdatedAt).HasColumnName("updated_at");
        builder.Property(x => x.UpdatedBy).HasColumnName("updated_by");

        builder.HasOne<Comment>()
            .WithMany()
            .HasForeignKey(x => x.ParentId)
            .OnDelete(DeleteBehavior.Restrict);

        // The comments of a Workspace over a window (the collaboration activity report). Built CONCURRENTLY by the migration.
        builder.HasIndex(x => new { x.WorkspaceId, x.CreatedAt })
            .HasFilter("deleted_at IS NULL")
            .HasDatabaseName("ix_comments_workspace_created_at");

        // Comment search matches the text inside the jsonb string through the expression trigram index
        // ix_comments_content_trgm on (content #>> '{}'), which migration AddCommentContentSearchIndex creates in SQL.
    }
}
