using Notrelix.Domain.Billing.Operations;

namespace Notrelix.Infrastructure.Data.Configurations.Billing;

public class BillingOperationConfiguration : IEntityTypeConfiguration<BillingOperation>
{
    public void Configure(EntityTypeBuilder<BillingOperation> builder)
    {
        builder.ToTable("billing_operations", DbSchemas.Billing);

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();

        builder.Property(x => x.AccountId).HasColumnName("account_id").IsRequired();
        builder.Property(x => x.OriginWorkspaceId).HasColumnName("origin_workspace_id").IsRequired();
        builder.Property(x => x.RequestedBy).HasColumnName("requested_by").IsRequired();
        builder.Property(x => x.Kind).HasColumnName("kind").HasConversion<string>().IsRequired().HasMaxLength(20);
        builder.Property(x => x.PlanId).HasColumnName("plan_id");
        builder.Property(x => x.PlanFamily).HasColumnName("plan_family").HasMaxLength(64);
        builder.Property(x => x.InvoiceId).HasColumnName("invoice_id");
        builder.Property(x => x.SubscriptionId).HasColumnName("subscription_id");
        builder.Property(x => x.Status).HasColumnName("status").HasConversion<string>().IsRequired().HasMaxLength(20);
        builder.Property(x => x.Attempts).HasColumnName("attempts").IsRequired().HasDefaultValue(0);
        builder.Property(x => x.LeaseUntil).HasColumnName("lease_until");
        builder.Property(x => x.ErrorCode).HasColumnName("error_code").HasMaxLength(100);
        builder.Property(x => x.ResultUrl).HasColumnName("result_url").HasMaxLength(2048);
        builder.Property(x => x.ExpiresAt).HasColumnName("expires_at");
        builder.Property(x => x.RequestedAt).HasColumnName("requested_at").IsRequired();
        builder.Property(x => x.SettledAt).HasColumnName("settled_at");

        builder.HasIndex(x => new { x.AccountId, x.RequestedAt }).HasDatabaseName("idx_billing_operations_account_requested");
        builder.HasIndex(x => new { x.InvoiceId, x.RequestedAt })
            .HasFilter("invoice_id IS NOT NULL")
            .HasDatabaseName("idx_billing_operations_invoice");
        builder.HasIndex(x => new { x.SubscriptionId, x.RequestedAt })
            .HasFilter("subscription_id IS NOT NULL")
            .HasDatabaseName("idx_billing_operations_subscription");
        // The worker's work list: only unsettled rows, so settled history never slows the pass.
        builder.HasIndex(x => new { x.LeaseUntil, x.RequestedAt })
            .HasFilter("status = 'Pending'")
            .HasDatabaseName("idx_billing_operations_pending");
    }
}
