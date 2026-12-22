using Notrelix.Domain.Automation.Switch;

namespace Notrelix.Infrastructure.Data.Configurations.Automation;

public class WorkspaceAutomationSwitchConfiguration : IEntityTypeConfiguration<WorkspaceAutomationSwitch>
{
    public void Configure(EntityTypeBuilder<WorkspaceAutomationSwitch> builder)
    {
        builder.ToTable("workspace_automation_switches", DbSchemas.Automation);

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id");

        builder.Property(x => x.AccountId).HasColumnName("account_id").IsRequired();
        builder.Property(x => x.WorkspaceId).HasColumnName("workspace_id").IsRequired();
        builder.Property(x => x.IsPaused).HasColumnName("is_paused").IsRequired();
        builder.Property(x => x.PausedAt).HasColumnName("paused_at");
        builder.Property(x => x.PausedBy).HasColumnName("paused_by");

        builder.Property(x => x.CreatedAt).HasColumnName("created_at");
        builder.Property(x => x.CreatedBy).HasColumnName("created_by");
        builder.Property(x => x.UpdatedAt).HasColumnName("updated_at");
        builder.Property(x => x.UpdatedBy).HasColumnName("updated_by");

        // One row per workspace: the unique index is also what the evaluator's read by workspace uses.
        builder.HasIndex(x => x.WorkspaceId).IsUnique().HasDatabaseName("ux_workspace_automation_switches_workspace");
    }
}
