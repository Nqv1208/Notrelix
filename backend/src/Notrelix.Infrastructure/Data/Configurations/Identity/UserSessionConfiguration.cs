using Notrelix.Domain.Identity.Sessions;

namespace Notrelix.Infrastructure.Data.Configurations.Identity;

public class UserSessionConfiguration : IEntityTypeConfiguration<UserSession>
{
    public void Configure(EntityTypeBuilder<UserSession> builder)
    {
        builder.ToTable("user_sessions", DbSchemas.Identity);

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id");

        builder.Property(x => x.UserId).HasColumnName("user_id").IsRequired();
        builder.Property(x => x.Status).HasColumnName("status").HasConversion<string>().IsRequired().HasMaxLength(50);
        builder.Property(x => x.IpAddress).HasColumnName("ip_address").HasMaxLength(45);
        builder.Property(x => x.UserAgent).HasColumnName("user_agent").HasMaxLength(512);
        builder.Property(x => x.ClientKind).HasColumnName("client_kind").HasMaxLength(16).IsRequired().HasDefaultValue(SessionClientKinds.Web);
        builder.Property(x => x.DeviceName).HasColumnName("device_name").HasMaxLength(64);
        builder.Property(x => x.ExpiresAt).HasColumnName("expires_at").IsRequired();

        builder.OwnsOne(x => x.RefreshTokenHash, token =>
        {
            token.Property(t => t.Hash).HasColumnName("refresh_token_hash").IsRequired();
            token.HasIndex(t => t.Hash).HasDatabaseName("idx_user_sessions_refresh_token_hash");
        });

        builder.Property(x => x.PreviousRefreshTokenHash).HasColumnName("previous_refresh_token_hash");
        builder.Property(x => x.RotatedAt).HasColumnName("rotated_at");

        builder.Property(x => x.CreatedAt).HasColumnName("created_at");
        builder.Property(x => x.CreatedBy).HasColumnName("created_by");
        builder.Property(x => x.UpdatedAt).HasColumnName("updated_at");
        builder.Property(x => x.UpdatedBy).HasColumnName("updated_by");

        builder.HasIndex(x => x.UserId).HasDatabaseName("idx_user_sessions_user_id");
        builder.HasIndex(x => x.ExpiresAt).HasDatabaseName("idx_user_sessions_expires");
        builder.HasIndex(x => x.PreviousRefreshTokenHash).HasDatabaseName("idx_user_sessions_previous_refresh_token_hash");
    }
}
