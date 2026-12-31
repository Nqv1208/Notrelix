using Notrelix.Domain.Billing.Subscriptions;

namespace Notrelix.Infrastructure.Data.Configurations.Billing;

public class SubscriptionConfiguration : IEntityTypeConfiguration<Subscription>
{
    public void Configure(EntityTypeBuilder<Subscription> builder)
    {
        builder.ToTable("subscriptions", DbSchemas.Billing);

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id");

        builder.Property(x => x.AccountId).HasColumnName("account_id").IsRequired();
        builder.Property(x => x.WorkspaceId).HasColumnName("workspace_id");
        builder.Property(x => x.PlanId).HasColumnName("plan_id").IsRequired();
        builder.Property(x => x.Status).HasColumnName("status").HasConversion<string>().IsRequired().HasMaxLength(50);
        builder.Property(x => x.Tier).HasColumnName("tier").HasConversion<string>().IsRequired().HasMaxLength(50);
        builder.Property(x => x.CurrentPeriodStart).HasColumnName("current_period_start").IsRequired();
        builder.Property(x => x.CurrentPeriodEnd).HasColumnName("current_period_end").IsRequired();
        builder.Property(x => x.CancelAtPeriodEnd).HasColumnName("cancel_at_period_end");
        builder.Property(x => x.CancellationChangedAt).HasColumnName("cancellation_changed_at");
        builder.Property(x => x.ScheduledPlanId).HasColumnName("scheduled_plan_id");
        builder.Property(x => x.ScheduledPlanAt).HasColumnName("scheduled_plan_at");
        builder.Property(x => x.ScheduledPlanSetAt).HasColumnName("scheduled_plan_set_at");
        builder.Property(x => x.ProviderScheduleId).HasColumnName("provider_schedule_id").HasMaxLength(255);
        builder.Property(x => x.ProviderSubscriptionId).HasColumnName("provider_subscription_id").HasMaxLength(255);
        builder.Property(x => x.LastAppliedProviderCreatedAt).HasColumnName("last_applied_provider_created_at");
        builder.Property(x => x.LastAppliedProviderEventId).HasColumnName("last_applied_provider_event_id").HasMaxLength(256);
        builder.Property(x => x.LastAppliedProviderEventRank).HasColumnName("last_applied_provider_event_rank").IsRequired().HasDefaultValue(0);
        builder.Property(x => x.BilledQuantity).HasColumnName("billed_quantity");
        builder.Property(x => x.PastDueSince).HasColumnName("past_due_since");
        builder.Property(x => x.TrialedPlanFamilies).HasColumnName("trialed_plan_families").HasColumnType("text[]")
            .HasDefaultValueSql("'{}'::text[]").IsRequired();

        builder.Property(x => x.CreatedAt).HasColumnName("created_at");
        builder.Property(x => x.CreatedBy).HasColumnName("created_by");
        builder.Property(x => x.UpdatedAt).HasColumnName("updated_at");
        builder.Property(x => x.UpdatedBy).HasColumnName("updated_by");

        builder.HasIndex(x => x.WorkspaceId).HasDatabaseName("idx_subscriptions_workspace_id");
        builder.HasIndex(x => x.PlanId).HasDatabaseName("idx_subscriptions_plan_id");

        // One open account-level subscription per account: two concurrent first plan changes, or a plan change racing the default
        // subscription of the lifecycle worker, cannot create two.
        builder.HasIndex(x => x.AccountId)
            .IsUnique()
            .HasFilter("workspace_id IS NULL AND status IN ('Trialing', 'Active', 'PastDue', 'Unpaid', 'Incomplete')")
            .HasDatabaseName("ux_subscriptions_open_account");

        // A provider subscription object is linked to one row only.
        builder.HasIndex(x => x.ProviderSubscriptionId)
            .IsUnique()
            .HasFilter("provider_subscription_id IS NOT NULL")
            .HasDatabaseName("idx_subscriptions_provider_subscription_id");
    }
}
