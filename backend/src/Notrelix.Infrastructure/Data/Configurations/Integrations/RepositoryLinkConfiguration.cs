using Notrelix.Domain.Integrations.Repositories;

namespace Notrelix.Infrastructure.Data.Configurations.Integrations;

public class RepositoryLinkConfiguration : IEntityTypeConfiguration<RepositoryLink>
{
    public void Configure(EntityTypeBuilder<RepositoryLink> builder)
    {
        builder.ToTable("repository_links", DbSchemas.Integration);

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id");
        builder.Property(x => x.AccountId).HasColumnName("account_id").IsRequired();
        builder.Property(x => x.WorkspaceId).HasColumnName("workspace_id").IsRequired();
        builder.Property(x => x.ConnectionId).HasColumnName("connection_id").IsRequired();
        builder.Property(x => x.Repository).HasColumnName("repository").IsRequired().HasMaxLength(RepositoryLink.MaxRepositoryLength);
        builder.Property(x => x.WebhookPath).HasColumnName("webhook_path").IsRequired().HasMaxLength(64);
        builder.Property(x => x.ProviderHookId).HasColumnName("provider_hook_id");
        builder.Property(x => x.BoardId).HasColumnName("board_id");
        builder.Property(x => x.SyncStartedAt).HasColumnName("sync_started_at");
        builder.Property(x => x.SyncStoppedReason).HasColumnName("sync_stopped_reason").HasMaxLength(100);
        builder.Property(x => x.ProviderRetryAt).HasColumnName("provider_retry_at");
        builder.Property(x => x.ImportPage).HasColumnName("import_page");
        builder.Property(x => x.ImportedCount).HasColumnName("imported_count");
        builder.Property(x => x.ImportError).HasColumnName("import_error").HasMaxLength(100);
        builder.Property(x => x.ImportFinishedAt).HasColumnName("import_finished_at");

        builder.Ignore(x => x.IsDeleted);
        builder.Property(x => x.DeletedAt).HasColumnName("deleted_at");
        builder.Property(x => x.DeletedBy).HasColumnName("deleted_by");
        builder.Property(x => x.DeleteReason).HasColumnName("delete_reason");
        builder.Property(x => x.CreatedAt).HasColumnName("created_at");
        builder.Property(x => x.CreatedBy).HasColumnName("created_by");
        builder.Property(x => x.UpdatedAt).HasColumnName("updated_at");
        builder.Property(x => x.UpdatedBy).HasColumnName("updated_by");

        builder.HasIndex(x => new { x.WorkspaceId, x.Repository }).IsUnique().HasFilter("deleted_at IS NULL")
            .HasDatabaseName("ux_repository_links_workspace_repository");
        builder.HasIndex(x => x.WebhookPath).IsUnique().HasDatabaseName("ux_repository_links_webhook_path");
    }
}
