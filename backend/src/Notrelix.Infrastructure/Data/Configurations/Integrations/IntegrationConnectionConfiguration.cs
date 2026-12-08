using Notrelix.Domain.Integrations.Connections;

namespace Notrelix.Infrastructure.Data.Configurations.Integrations;

public class IntegrationConnectionConfiguration : IEntityTypeConfiguration<IntegrationConnection>
{
    public void Configure(EntityTypeBuilder<IntegrationConnection> builder)
    {
        builder.ToTable("integration_connections", DbSchemas.Integration);

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id");

        builder.Property(x => x.AccountId).HasColumnName("account_id").IsRequired();
        builder.Property(x => x.WorkspaceId).HasColumnName("workspace_id").IsRequired();
        builder.Property(x => x.Provider).HasColumnName("provider").HasConversion<string>().IsRequired().HasMaxLength(100);
        builder.Property(x => x.Status).HasColumnName("status").HasConversion<string>().IsRequired().HasMaxLength(50);
        builder.Property(x => x.ProviderAccountId).HasColumnName("provider_account_id").HasMaxLength(256);
        builder.Property(x => x.ProviderAccountName).HasColumnName("provider_account_name").HasMaxLength(256);
        builder.Property(x => x.ConfigurationKind).HasColumnName("configuration_kind").HasMaxLength(64);
        builder.Property(x => x.ConfigurationVersion).HasColumnName("configuration_version").HasDefaultValue(0);
        builder.Property(x => x.ExpiresAt).HasColumnName("expires_at");
        builder.Property(x => x.RefreshLeaseUntil).HasColumnName("refresh_lease_until");
        builder.Property(x => x.TargetUrl).HasColumnName("target_url").HasMaxLength(2048);
        builder.Property(x => x.LastSuccessAt).HasColumnName("last_success_at");
        builder.Property(x => x.LastErrorAt).HasColumnName("last_error_at");
        builder.Property(x => x.RateLimitedUntil).HasColumnName("rate_limited_until");

        builder.Ignore(x => x.IsDeleted);
        builder.Property(x => x.DeletedAt).HasColumnName("deleted_at");
        builder.Property(x => x.DeletedBy).HasColumnName("deleted_by");
        builder.Property(x => x.DeleteReason).HasColumnName("delete_reason");
        builder.Property(x => x.CreatedAt).HasColumnName("created_at");
        builder.Property(x => x.CreatedBy).HasColumnName("created_by");
        builder.Property(x => x.UpdatedAt).HasColumnName("updated_at");
        builder.Property(x => x.UpdatedBy).HasColumnName("updated_by");

        builder.Property(x => x.CurrentSecretVersion).HasColumnName("current_secret_version").HasMaxLength(256);
        builder.Property(x => x.SecretRotatedAt).HasColumnName("secret_rotated_at");

        builder.Ignore(x => x.CurrentSecretRef);

        builder.HasMany(x => x.Scopes)
            .WithOne()
            .HasForeignKey(x => x.ConnectionId);

        builder.HasIndex(x => x.WorkspaceId).HasDatabaseName("idx_integration_connections_workspace_id");
    }
}
