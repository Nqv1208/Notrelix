using Notrelix.Domain.Documents.Collab;
using Notrelix.Domain.Documents.Pages;

namespace Notrelix.Infrastructure.Data.Configurations.Documents;

public class PageCollabStateConfiguration : IEntityTypeConfiguration<PageCollabState>
{
    public void Configure(EntityTypeBuilder<PageCollabState> builder)
    {
        builder.ToTable("page_collab_state", DbSchemas.Docs);

        builder.HasKey(x => x.PageId);
        builder.Property(x => x.PageId).HasColumnName("page_id").ValueGeneratedNever();

        builder.Property(x => x.AccountId).HasColumnName("account_id").IsRequired();
        builder.Property(x => x.WorkspaceId).HasColumnName("workspace_id").IsRequired();
        builder.Property(x => x.Epoch).HasColumnName("epoch").IsRequired();
        builder.Property(x => x.Snapshot).HasColumnName("snapshot").HasColumnType("bytea");
        builder.Property(x => x.SnapshotSeq).HasColumnName("snapshot_seq").IsRequired().HasDefaultValue(0L);
        builder.Property(x => x.LastSeq).HasColumnName("last_seq").IsRequired().HasDefaultValue(0L);
        builder.Property(x => x.LastProjectedSeq).HasColumnName("last_projected_seq").IsRequired().HasDefaultValue(0L);
        builder.Property(x => x.StateBytes).HasColumnName("state_bytes").IsRequired().HasDefaultValue(0);
        builder.Property(x => x.SchemaVersion).HasColumnName("schema_version").IsRequired();
        builder.Property(x => x.Health).HasColumnName("health").HasConversion<string>().IsRequired().HasMaxLength(32);
        builder.Property(x => x.SeededFromVersion).HasColumnName("seeded_from_version");
        builder.Property(x => x.UpdatedAt).HasColumnName("updated_at").IsRequired();

        builder.HasOne<Page>().WithOne().HasForeignKey<PageCollabState>(x => x.PageId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(x => x.WorkspaceId).HasDatabaseName("idx_page_collab_state_workspace_id");
    }
}
