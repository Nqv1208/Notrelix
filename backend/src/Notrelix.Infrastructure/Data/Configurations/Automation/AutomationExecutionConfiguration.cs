using Notrelix.Domain.Automation.Executions;
using Notrelix.Domain.Automation.Rules;

namespace Notrelix.Infrastructure.Data.Configurations.Automation;

public class AutomationExecutionConfiguration : IEntityTypeConfiguration<AutomationExecution>
{
    public void Configure(EntityTypeBuilder<AutomationExecution> builder)
    {
        builder.ToTable("automation_executions", DbSchemas.Automation);

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id");

        builder.Property(x => x.AccountId).HasColumnName("account_id").IsRequired();
        builder.Property(x => x.WorkspaceId).HasColumnName("workspace_id").IsRequired();
        builder.Property(x => x.RuleId).HasColumnName("rule_id").IsRequired();
        builder.Property(x => x.TriggerId).HasColumnName("trigger_id").IsRequired();
        builder.Property(x => x.Status).HasColumnName("status").HasConversion<string>().IsRequired().HasMaxLength(50);
        builder.Property(x => x.StartedAt).HasColumnName("started_at").IsRequired();
        builder.Property(x => x.FinishedAt).HasColumnName("finished_at");
        builder.Property(x => x.Error).HasColumnName("error");
        // UC-AUT-I04: the stable failure class is stored as its code (never the C# name), so a rename cannot change the data.
        builder.Property(x => x.FailureClass)
            .HasColumnName("failure_class")
            .HasConversion(
                failureClass => failureClass == null ? null : failureClass.Value.Code(),
                code => code == null ? null : ParseFailureClass(code))
            .HasMaxLength(50);
        builder.Property(x => x.Payload).HasColumnName("payload").HasColumnType("jsonb");
        builder.Property(x => x.AttemptCount).HasColumnName("attempt_count");
        builder.Property(x => x.LastResponse).HasColumnName("last_response");
        builder.Property(x => x.CausationExecutionId).HasColumnName("causation_execution_id");
        builder.Property(x => x.ChainDepth).HasColumnName("chain_depth").HasDefaultValue(0).IsRequired();

        builder.Property(x => x.RuleVersion).HasColumnName("rule_version");
        builder.Property(x => x.ConfigurationSnapshot).HasColumnName("configuration_snapshot");

        builder.Property(x => x.TriggerItemId).HasColumnName("trigger_item_id");
        builder.Property(x => x.TriggerActorUserId).HasColumnName("trigger_actor_user_id");
        builder.Property(x => x.ScheduledOccurrenceId).HasColumnName("scheduled_occurrence_id");
        builder.Property(x => x.RerunOfExecutionId).HasColumnName("rerun_of_execution_id");
        builder.Property(x => x.RerunStepIndex).HasColumnName("rerun_step_index");

        builder.Property(x => x.CreatedAt).HasColumnName("created_at");
        builder.Property(x => x.CreatedBy).HasColumnName("created_by");
        builder.Property(x => x.UpdatedAt).HasColumnName("updated_at");
        builder.Property(x => x.UpdatedBy).HasColumnName("updated_by");

        builder.HasMany(x => x.Steps)
            .WithOne()
            .HasForeignKey(x => x.ExecutionId);

        builder.HasOne<AutomationRule>()
            .WithMany()
            .HasForeignKey(x => x.RuleId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(x => x.RuleId).HasDatabaseName("idx_automation_executions_rule_id");
        builder.HasIndex(x => x.RerunOfExecutionId).HasDatabaseName("idx_automation_executions_rerun_of").HasFilter("rerun_of_execution_id IS NOT NULL");
        builder.HasIndex(x => x.Status).HasDatabaseName("idx_automation_executions_status");
        // UC-AUT-N01: the operator counts what finished in the last day among 400 days of kept history.
        builder.HasIndex(x => x.FinishedAt).HasDatabaseName("idx_automation_executions_finished_at");

        // Duplicate-trigger identity: one execution per
        // (rule, source trigger) pair for event-driven triggers.
        builder.HasIndex(x => new { x.RuleId, x.TriggerId })
            .IsUnique()
            .HasDatabaseName("ux_automation_executions_rule_trigger")
            .HasFilter("trigger_id IS NOT NULL");
    }

    private static AutomationFailureClass ParseFailureClass(string code) =>
        AutomationFailureClassification.TryParse(code, out var parsed)
            ? parsed
            : throw new InvalidOperationException($"Unknown automation failure class code '{code}'.");
}
