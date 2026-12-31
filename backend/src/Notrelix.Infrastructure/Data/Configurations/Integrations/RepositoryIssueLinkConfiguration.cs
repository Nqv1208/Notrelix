using Notrelix.Domain.Integrations.Repositories;

namespace Notrelix.Infrastructure.Data.Configurations.Integrations;

public class RepositoryIssueLinkConfiguration : IEntityTypeConfiguration<RepositoryIssueLink>
{
    public void Configure(EntityTypeBuilder<RepositoryIssueLink> builder)
    {
        builder.ToTable("repository_issue_links", DbSchemas.Integration);

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id");
        builder.Property(x => x.AccountId).HasColumnName("account_id").IsRequired();
        builder.Property(x => x.WorkspaceId).HasColumnName("workspace_id").IsRequired();
        builder.Property(x => x.RepositoryLinkId).HasColumnName("repository_link_id").IsRequired();
        builder.Property(x => x.IssueNumber).HasColumnName("issue_number");
        builder.Property(x => x.ItemId).HasColumnName("item_id").IsRequired();
        builder.Property(x => x.TitleHash).HasColumnName("title_hash").IsRequired().HasMaxLength(64);
        builder.Property(x => x.BodyHash).HasColumnName("body_hash").IsRequired().HasMaxLength(64);
        builder.Property(x => x.Closed).HasColumnName("closed");
        builder.Property(x => x.TitleFrozen).HasColumnName("title_frozen");
        builder.Property(x => x.BodyFrozen).HasColumnName("body_frozen");
        builder.Property(x => x.ItemVersion).HasColumnName("item_version");
        builder.Property(x => x.IssueUpdatedAt).HasColumnName("issue_updated_at");
        builder.Property(x => x.Detached).HasColumnName("detached");
        builder.Property(x => x.NextAttemptAt).HasColumnName("next_attempt_at");
        builder.Property(x => x.LastConflictAt).HasColumnName("last_conflict_at");
        builder.Property(x => x.CreatedAt).HasColumnName("created_at");
        builder.Property(x => x.CreatedBy).HasColumnName("created_by");
        builder.Property(x => x.UpdatedAt).HasColumnName("updated_at");
        builder.Property(x => x.UpdatedBy).HasColumnName("updated_by");

        builder.HasIndex(x => new { x.RepositoryLinkId, x.IssueNumber }).IsUnique()
            .HasDatabaseName("ux_repository_issue_links_issue");
        builder.HasIndex(x => new { x.WorkspaceId, x.ItemId }).HasDatabaseName("ix_repository_issue_links_item");
    }
}
