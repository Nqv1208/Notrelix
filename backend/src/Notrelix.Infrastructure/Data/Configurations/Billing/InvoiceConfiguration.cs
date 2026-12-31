using Notrelix.Domain.Billing.Payments;

namespace Notrelix.Infrastructure.Data.Configurations.Billing;

public class InvoiceConfiguration : IEntityTypeConfiguration<Invoice>
{
    public void Configure(EntityTypeBuilder<Invoice> builder)
    {
        builder.ToTable("invoices", DbSchemas.Billing);

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id");

        builder.Property(x => x.AccountId).HasColumnName("account_id").IsRequired();
        builder.Property(x => x.WorkspaceId).HasColumnName("workspace_id");
        builder.Property(x => x.SubscriptionId).HasColumnName("subscription_id");
        builder.Property(x => x.Number).HasColumnName("number").IsRequired().HasMaxLength(100);
        builder.Property(x => x.Status).HasColumnName("status").HasConversion<string>().IsRequired().HasMaxLength(50);
        builder.Property(x => x.DueAt).HasColumnName("due_at");

        builder.Property(x => x.ProviderInvoiceId).HasColumnName("provider_invoice_id").HasMaxLength(255);
        // Three decimals: the currencies with the smallest minor unit have thousandths.
        builder.Property(x => x.AmountDue).HasColumnName("amount_due").HasColumnType("decimal(18,3)");
        builder.Property(x => x.Subtotal).HasColumnName("subtotal").HasColumnType("decimal(18,3)");
        builder.Property(x => x.Discount).HasColumnName("discount").HasColumnType("decimal(18,3)");
        builder.Property(x => x.Tax).HasColumnName("tax").HasColumnType("decimal(18,3)");
        builder.Property(x => x.BuyerName).HasColumnName("buyer_name").HasMaxLength(200);
        builder.Property(x => x.BuyerTaxId).HasColumnName("buyer_tax_id").HasMaxLength(64);
        builder.Property(x => x.LinesTruncated).HasColumnName("lines_truncated").IsRequired().HasDefaultValue(false);
        builder.Property(x => x.CreditedAmount).HasColumnName("credited_amount").HasColumnType("decimal(18,3)").IsRequired().HasDefaultValue(0m);
        builder.Property(x => x.IssuedAt).HasColumnName("issued_at");
        builder.Property(x => x.PaidAt).HasColumnName("paid_at");
        builder.Property(x => x.PaymentAttempts).HasColumnName("payment_attempts").IsRequired().HasDefaultValue(0);
        builder.Property(x => x.LastPaymentFailedAt).HasColumnName("last_payment_failed_at");
        builder.Property(x => x.LastAppliedProviderCreatedAt).HasColumnName("last_applied_provider_created_at");
        builder.Property(x => x.LastAppliedProviderEventId).HasColumnName("last_applied_provider_event_id").HasMaxLength(256);

        builder.HasMany(x => x.Lines)
            .WithOne()
            .HasForeignKey(x => x.InvoiceId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.OwnsOne(x => x.Amount, p =>
        {
            p.Property(m => m.Amount).HasColumnName("amount_value").HasColumnType("decimal(18,3)").IsRequired();
            p.Property(m => m.Currency).HasColumnName("amount_currency").IsRequired().HasMaxLength(3).HasDefaultValue("USD");
        });

        builder.Property(x => x.CreatedAt).HasColumnName("created_at");
        builder.Property(x => x.CreatedBy).HasColumnName("created_by");
        builder.Property(x => x.UpdatedAt).HasColumnName("updated_at");
        builder.Property(x => x.UpdatedBy).HasColumnName("updated_by");

        builder.HasIndex(x => x.WorkspaceId).HasDatabaseName("idx_invoices_workspace_id");
        builder.HasIndex(x => x.SubscriptionId).HasDatabaseName("idx_invoices_subscription_id");
        builder.HasIndex(x => x.ProviderInvoiceId).IsUnique().HasDatabaseName("ux_invoices_provider_invoice_id");
        builder.HasIndex(x => new { x.AccountId, x.IssuedAt, x.Id }).HasDatabaseName("idx_invoices_account_issued");
    }
}
