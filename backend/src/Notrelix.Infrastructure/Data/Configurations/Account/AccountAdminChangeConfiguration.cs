using Notrelix.Domain.Accounts.Audit;

namespace Notrelix.Infrastructure.Data.Configurations.Account;

public class AccountAdminChangeConfiguration : IEntityTypeConfiguration<AccountAdminChange>
{
    public void Configure(EntityTypeBuilder<AccountAdminChange> builder)
    {
        builder.ToTable("account_admin_changes", DbSchemas.Account);

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id");

        builder.Property(x => x.AccountId).HasColumnName("account_id").IsRequired();
        builder.Property(x => x.Kind).HasColumnName("kind").IsRequired().HasMaxLength(40);
        builder.Property(x => x.ActorUserId).HasColumnName("actor_user_id");
        builder.Property(x => x.ActorSource).HasColumnName("actor_source").HasMaxLength(32);
        builder.Property(x => x.Summary).HasColumnName("summary").IsRequired().HasMaxLength(AccountAdminChange.MaxSummaryLength);
        builder.Property(x => x.OccurredAt).HasColumnName("occurred_at").IsRequired();

        builder.HasIndex(x => new { x.AccountId, x.OccurredAt }).HasDatabaseName("idx_account_admin_changes_account_time");
    }
}
