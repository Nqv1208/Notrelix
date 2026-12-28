using Notrelix.Domain.Billing.Payments;

namespace Notrelix.Infrastructure.Data.Configurations.Billing;

public class PaymentMethodConfiguration : IEntityTypeConfiguration<PaymentMethod>
{
    public void Configure(EntityTypeBuilder<PaymentMethod> builder)
    {
        builder.ToTable("payment_methods", DbSchemas.Billing);

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id");

        builder.Property(x => x.AccountId).HasColumnName("account_id").IsRequired();
        builder.Property(x => x.WorkspaceId).HasColumnName("workspace_id").IsRequired();
        builder.Property(x => x.Provider).HasColumnName("provider").HasConversion<string>().IsRequired().HasMaxLength(50);
        builder.Property(x => x.ProviderMethodId).HasColumnName("provider_method_id").IsRequired().HasMaxLength(256);
        builder.Property(x => x.Last4).HasColumnName("last4").IsRequired().HasMaxLength(4);
        builder.Property(x => x.Brand).HasColumnName("brand").IsRequired().HasMaxLength(50);
        builder.Property(x => x.ExpiryMonth).HasColumnName("expiry_month").IsRequired();
        builder.Property(x => x.ExpiryYear).HasColumnName("expiry_year").IsRequired();
        builder.Property(x => x.DeclinedAt).HasColumnName("declined_at");
        builder.Property(x => x.NoticeKey).HasColumnName("notice_key").HasMaxLength(64);
        builder.Property(x => x.Status).HasColumnName("status").HasConversion<string>().IsRequired().HasMaxLength(50);
        builder.Property(x => x.IsDefault).HasColumnName("is_default");

        builder.Property(x => x.CreatedAt).HasColumnName("created_at");
        builder.Property(x => x.CreatedBy).HasColumnName("created_by");
        builder.Property(x => x.UpdatedAt).HasColumnName("updated_at");
        builder.Property(x => x.UpdatedBy).HasColumnName("updated_by");

        builder.HasIndex(x => x.WorkspaceId).HasDatabaseName("idx_payment_methods_workspace_id");
        // One provider method is one row, and an account has at most one active default: the bounded functions keep to it, the
        // indexes make a bypass fail instead of leaving two defaults.
        builder.HasIndex(x => new { x.Provider, x.ProviderMethodId }).IsUnique().HasDatabaseName("ux_payment_methods_provider_method");
        builder.HasIndex(x => x.AccountId).IsUnique().HasDatabaseName("ux_payment_methods_account_default")
            .HasFilter("is_default AND status = 'Active'");
    }
}
