using Notrelix.Domain.Documents.Collab;

namespace Notrelix.Infrastructure.Data.Configurations.Documents;

public class PageCollabUpdateConfiguration : IEntityTypeConfiguration<PageCollabUpdate>
{
    public void Configure(EntityTypeBuilder<PageCollabUpdate> builder)
    {
        builder.ToTable("page_collab_update", DbSchemas.Docs);

        builder.HasKey(x => new { x.PageId, x.Epoch, x.Seq });
        builder.Property(x => x.PageId).HasColumnName("page_id").ValueGeneratedNever();
        builder.Property(x => x.Epoch).HasColumnName("epoch").ValueGeneratedNever();
        builder.Property(x => x.Seq).HasColumnName("seq").ValueGeneratedNever();

        builder.Property(x => x.AccountId).HasColumnName("account_id").IsRequired();
        builder.Property(x => x.WorkspaceId).HasColumnName("workspace_id").IsRequired();
        builder.Property(x => x.Update).HasColumnName("update").HasColumnType("bytea").IsRequired();
        builder.Property(x => x.ActorUserIds).HasColumnName("actor_user_ids").HasColumnType("uuid[]").IsRequired();
        builder.Property(x => x.CreatedAt).HasColumnName("created_at").IsRequired();

        builder.HasOne<PageCollabState>().WithMany().HasForeignKey(x => x.PageId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(x => x.WorkspaceId).HasDatabaseName("idx_page_collab_update_workspace_id");
    }
}
