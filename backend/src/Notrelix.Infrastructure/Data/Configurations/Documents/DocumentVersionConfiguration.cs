using Notrelix.Domain.Documents.Versions;

namespace Notrelix.Infrastructure.Data.Configurations.Documents;

public class DocumentVersionConfiguration : IEntityTypeConfiguration<DocumentVersion>
{
    public void Configure(EntityTypeBuilder<DocumentVersion> builder)
    {
        builder.ToTable("document_versions", DbSchemas.Docs);

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id");

        builder.Property(x => x.AccountId).HasColumnName("account_id").IsRequired();
        builder.Property(x => x.WorkspaceId).HasColumnName("workspace_id").IsRequired();
        builder.Property(x => x.PageId).HasColumnName("page_id").IsRequired();
        builder.Property(x => x.VersionNumber).HasColumnName("version_number").IsRequired();
        builder.Property(x => x.Snapshot).HasColumnName("snapshot").IsRequired();
        builder.Property(x => x.Kind).HasColumnName("kind").HasConversion<string>().IsRequired().HasMaxLength(50);
        builder.Property(x => x.ChangeSummary).HasColumnName("change_summary").HasMaxLength(2048);

        builder.Property(x => x.CreatedAt).HasColumnName("created_at");
        builder.Property(x => x.CreatedBy).HasColumnName("created_by");
        builder.Property(x => x.UpdatedAt).HasColumnName("updated_at");
        builder.Property(x => x.UpdatedBy).HasColumnName("updated_by");

        builder.HasIndex(x => new { x.PageId, x.VersionNumber }).IsUnique().HasDatabaseName("idx_document_versions_page_version");
        builder.HasIndex(x => x.WorkspaceId).HasDatabaseName("idx_document_versions_workspace_id");

        // The pages of a Workspace edited over a window (the documents activity report), answered from the index alone: a history
        // row carries the whole page content. Built CONCURRENTLY by the migration.
        builder.HasIndex(x => new { x.WorkspaceId, x.CreatedAt })
            .IncludeProperties(x => x.PageId)
            .HasDatabaseName("ix_document_versions_workspace_created_at");
    }
}
