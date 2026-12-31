using Notrelix.Domain.Billing.Customers;

namespace Notrelix.Infrastructure.Data.Configurations.Billing;

public class InvoiceProfileConfiguration : IEntityTypeConfiguration<InvoiceProfile>
{
    public void Configure(EntityTypeBuilder<InvoiceProfile> builder)
    {
        builder.ToTable("invoice_profiles", DbSchemas.Billing);

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id");

        builder.Property(x => x.AccountId).HasColumnName("account_id").IsRequired();
        builder.Property(x => x.Company).HasColumnName("company").IsRequired().HasMaxLength(200);
        builder.Property(x => x.TaxId).HasColumnName("tax_id").HasMaxLength(50);
        builder.Property(x => x.AddressLine).HasColumnName("address_line").IsRequired().HasMaxLength(200);
        builder.Property(x => x.City).HasColumnName("city").IsRequired().HasMaxLength(100);
        builder.Property(x => x.Country).HasColumnName("country").IsRequired().HasMaxLength(2);
        builder.Property(x => x.BillingEmail).HasColumnName("billing_email").IsRequired().HasMaxLength(254);
        builder.Property(x => x.Version).HasColumnName("version").IsRequired();
        builder.Property(x => x.SyncedVersion).HasColumnName("synced_version");
        builder.Property(x => x.UpdatedAt).HasColumnName("updated_at").IsRequired();

        builder.HasIndex(x => x.AccountId).IsUnique().HasDatabaseName("ux_invoice_profiles_account");
    }
}
