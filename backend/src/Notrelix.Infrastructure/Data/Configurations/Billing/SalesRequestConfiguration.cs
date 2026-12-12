using Notrelix.Domain.Billing.Sales;

namespace Notrelix.Infrastructure.Data.Configurations.Billing;

public class SalesRequestConfiguration : IEntityTypeConfiguration<SalesRequest>
{
    public void Configure(EntityTypeBuilder<SalesRequest> builder)
    {
        builder.ToTable("sales_requests", DbSchemas.Billing);

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id");

        builder.Property(x => x.AccountId).HasColumnName("account_id").IsRequired();
        builder.Property(x => x.OriginWorkspaceId).HasColumnName("origin_workspace_id").IsRequired();
        builder.Property(x => x.RequestedBy).HasColumnName("requested_by").IsRequired();
        builder.Property(x => x.PlanFamily).HasColumnName("plan_family").IsRequired().HasMaxLength(64);
        builder.Property(x => x.RequestedAt).HasColumnName("requested_at").IsRequired();

        builder.HasIndex(x => new { x.AccountId, x.PlanFamily, x.RequestedAt })
            .HasDatabaseName("idx_sales_requests_account_family_requested");
    }
}
