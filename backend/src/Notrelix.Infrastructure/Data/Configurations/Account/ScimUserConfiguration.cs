using Notrelix.Domain.Accounts.Scim;

namespace Notrelix.Infrastructure.Data.Configurations.Account;

public class ScimUserConfiguration : IEntityTypeConfiguration<ScimUser>
{
    public void Configure(EntityTypeBuilder<ScimUser> builder)
    {
        builder.ToTable("scim_users", DbSchemas.Account);

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id");
        builder.Property(x => x.AccountId).HasColumnName("account_id").IsRequired();
        builder.Property(x => x.UserId).HasColumnName("user_id").IsRequired();
        builder.Property(x => x.UserName).HasColumnName("user_name").IsRequired().HasMaxLength(ScimUser.MaxTextLength);
        builder.Property(x => x.ExternalId).HasColumnName("external_id").HasMaxLength(ScimUser.MaxTextLength);
        builder.Property(x => x.DisplayName).HasColumnName("display_name").IsRequired().HasMaxLength(256);
        builder.Property(x => x.GivenName).HasColumnName("given_name").HasMaxLength(256);
        builder.Property(x => x.FamilyName).HasColumnName("family_name").HasMaxLength(256);
        builder.Property(x => x.Active).HasColumnName("active").IsRequired();
        builder.Property(x => x.CreatedByDirectory).HasColumnName("created_by_directory").IsRequired();
        builder.Property(x => x.ProvisionedAt).HasColumnName("provisioned_at").IsRequired();
        builder.Property(x => x.ChangedAt).HasColumnName("changed_at").IsRequired();

        builder.Property(x => x.CreatedAt).HasColumnName("created_at");
        builder.Property(x => x.CreatedBy).HasColumnName("created_by");
        builder.Property(x => x.UpdatedAt).HasColumnName("updated_at");
        builder.Property(x => x.UpdatedBy).HasColumnName("updated_by");

        builder.HasIndex(x => new { x.AccountId, x.UserId }).IsUnique().HasDatabaseName("ux_scim_users_account_user");
        builder.HasIndex(x => new { x.AccountId, x.UserName }).IsUnique().HasDatabaseName("ux_scim_users_account_user_name");
        builder.HasIndex(x => new { x.AccountId, x.ExternalId }).IsUnique().HasDatabaseName("ux_scim_users_account_external_id");
    }
}
