namespace Notrelix.Infrastructure.Data.Rls;

public sealed class RlsPolicyApplier
{
    private readonly ApplicationDbContext _context;
    private readonly ILogger<RlsPolicyApplier> _logger;

    private static readonly string[] ScriptNames =
    [
        "Notrelix.Infrastructure.Data.Rls.RlsSqlScripts.001_roles.sql",
        "Notrelix.Infrastructure.Data.Rls.RlsSqlScripts.002_context_helpers.sql",
        "Notrelix.Infrastructure.Data.Rls.RlsSqlScripts.003_authz_access_helpers.sql",
        "Notrelix.Infrastructure.Data.Rls.RlsSqlScripts.004_policy_runtime.sql",
        "Notrelix.Infrastructure.Data.Rls.RlsSqlScripts.005_grants.sql",
        "Notrelix.Infrastructure.Data.Rls.RlsSqlScripts.006_policies_identity.sql",
        "Notrelix.Infrastructure.Data.Rls.RlsSqlScripts.007_policies_platform.sql",
        "Notrelix.Infrastructure.Data.Rls.RlsSqlScripts.008_policies_workspace_scoped_domain.sql",
        "Notrelix.Infrastructure.Data.Rls.RlsSqlScripts.009_policies_notifications_activity_search.sql",
        "Notrelix.Infrastructure.Data.Rls.RlsSqlScripts.010_policies_events_messaging_audit_ops.sql",
        "Notrelix.Infrastructure.Data.Rls.RlsSqlScripts.011_verification.sql",
        "Notrelix.Infrastructure.Data.Rls.RlsSqlScripts.012_principal_scopes.sql",
        "Notrelix.Infrastructure.Data.Rls.RlsSqlScripts.013_co_member_profiles.sql",
        "Notrelix.Infrastructure.Data.Rls.RlsSqlScripts.014_anonymous_scopes.sql",
        "Notrelix.Infrastructure.Data.Rls.RlsSqlScripts.015_internal_principals.sql",
        "Notrelix.Infrastructure.Data.Rls.RlsSqlScripts.016_policies_derived_scope.sql",
        "Notrelix.Infrastructure.Data.Rls.RlsSqlScripts.017_webhook_scope.sql",
        "Notrelix.Infrastructure.Data.Rls.RlsSqlScripts.018_billing_usage.sql",
        "Notrelix.Infrastructure.Data.Rls.RlsSqlScripts.019_policy_helpers_migrator_only.sql",
        "Notrelix.Infrastructure.Data.Rls.RlsSqlScripts.020_support_role_no_content.sql",
        "Notrelix.Infrastructure.Data.Rls.RlsSqlScripts.021_billing_and_account_writes.sql",
        "Notrelix.Infrastructure.Data.Rls.RlsSqlScripts.022_audit_append_only.sql",
        "Notrelix.Infrastructure.Data.Rls.RlsSqlScripts.023_custom_role_assignments.sql",
        "Notrelix.Infrastructure.Data.Rls.RlsSqlScripts.024_membership_end_access.sql",
        "Notrelix.Infrastructure.Data.Rls.RlsSqlScripts.025_invitee_invitations.sql",
        "Notrelix.Infrastructure.Data.Rls.RlsSqlScripts.026_authz_access_helpers_static.sql",
        "Notrelix.Infrastructure.Data.Rls.RlsSqlScripts.027_operator_console.sql",
        "Notrelix.Infrastructure.Data.Rls.RlsSqlScripts.028_deleted_workspaces.sql",
        "Notrelix.Infrastructure.Data.Rls.RlsSqlScripts.029_attachment_pending_uploads.sql",
        "Notrelix.Infrastructure.Data.Rls.RlsSqlScripts.030_chat_policy_fast_path.sql",
        "Notrelix.Infrastructure.Data.Rls.RlsSqlScripts.031_tenant_policy_fast_path.sql",
        "Notrelix.Infrastructure.Data.Rls.RlsSqlScripts.032_invitation_arm_prefilter.sql",
        "Notrelix.Infrastructure.Data.Rls.RlsSqlScripts.033_member_active_elsewhere.sql",
        "Notrelix.Infrastructure.Data.Rls.RlsSqlScripts.034_form_submit_scope.sql",
        "Notrelix.Infrastructure.Data.Rls.RlsSqlScripts.035_sso_scope.sql",
        "Notrelix.Infrastructure.Data.Rls.RlsSqlScripts.036_sso_identity_scope.sql",
        "Notrelix.Infrastructure.Data.Rls.RlsSqlScripts.037_public_page_scope.sql",
        "Notrelix.Infrastructure.Data.Rls.RlsSqlScripts.038_page_collab.sql",
        "Notrelix.Infrastructure.Data.Rls.RlsSqlScripts.039_account_membership_entry.sql",
        "Notrelix.Infrastructure.Data.Rls.RlsSqlScripts.040_billing_bounded_writes.sql",
        "Notrelix.Infrastructure.Data.Rls.RlsSqlScripts.041_access_change_log_worker_delete.sql",
        "Notrelix.Infrastructure.Data.Rls.RlsSqlScripts.042_billing_sales_requests.sql",
        "Notrelix.Infrastructure.Data.Rls.RlsSqlScripts.043_billing_trial_start.sql",
        "Notrelix.Infrastructure.Data.Rls.RlsSqlScripts.044_billing_operations.sql",
        "Notrelix.Infrastructure.Data.Rls.RlsSqlScripts.045_ordered_delivery.sql",
        "Notrelix.Infrastructure.Data.Rls.RlsSqlScripts.047_operator_dead_letters.sql",
        "Notrelix.Infrastructure.Data.Rls.RlsSqlScripts.048_account_owner_step_down.sql",
        "Notrelix.Infrastructure.Data.Rls.RlsSqlScripts.049_account_create.sql",
        "Notrelix.Infrastructure.Data.Rls.RlsSqlScripts.050_billing_payment_methods.sql",
        "Notrelix.Infrastructure.Data.Rls.RlsSqlScripts.051_billing_invoice_operations.sql",
        "Notrelix.Infrastructure.Data.Rls.RlsSqlScripts.052_billing_subscription_operations.sql",
        "Notrelix.Infrastructure.Data.Rls.RlsSqlScripts.053_analytics_projection_health.sql",
        "Notrelix.Infrastructure.Data.Rls.RlsSqlScripts.054_item_value_read_fast_path.sql",
        "Notrelix.Infrastructure.Data.Rls.RlsSqlScripts.056_automation_health.sql",
        "Notrelix.Infrastructure.Data.Rls.RlsSqlScripts.057_child_row_read_fast_path.sql",
        "Notrelix.Infrastructure.Data.Rls.RlsSqlScripts.058_operator_usage_totals.sql",
        "Notrelix.Infrastructure.Data.Rls.RlsSqlScripts.059_identity_security_events.sql",
        "Notrelix.Infrastructure.Data.Rls.RlsSqlScripts.060_member_mfa_reset.sql",
        "Notrelix.Infrastructure.Data.Rls.RlsSqlScripts.061_billing_over_limit.sql",
        "Notrelix.Infrastructure.Data.Rls.RlsSqlScripts.062_scim.sql",
        "Notrelix.Infrastructure.Data.Rls.RlsSqlScripts.063_billing_plan_change_operations.sql",
        "Notrelix.Infrastructure.Data.Rls.RlsSqlScripts.064_repository_links.sql",
        "Notrelix.Infrastructure.Data.Rls.RlsSqlScripts.065_billing_invoice_profiles.sql",
        "Notrelix.Infrastructure.Data.Rls.RlsSqlScripts.066_billing_operator_invoices.sql",
        "Notrelix.Infrastructure.Data.Rls.RlsSqlScripts.067_billing_usage_metering.sql",
        "Notrelix.Infrastructure.Data.Rls.RlsSqlScripts.068_billing_usage_repair.sql",
        "Notrelix.Infrastructure.Data.Rls.RlsSqlScripts.072_repository_issue_links.sql",
    ];

    public RlsPolicyApplier(ApplicationDbContext context, ILogger<RlsPolicyApplier> logger)
    {
        _context = context;
        _logger = logger;
    }

    public async Task ApplyAsync(CancellationToken ct = default)
    {
        var assembly = typeof(RlsPolicyApplier).Assembly;
        var connection = (NpgsqlConnection)_context.Database.GetDbConnection();

        if (connection.State != System.Data.ConnectionState.Open)
        {
            await connection.OpenAsync(ct);
        }

        var availableResources = assembly.GetManifestResourceNames()
            .OrderBy(x => x)
            .ToArray();

        foreach (var name in availableResources)
        {
            _logger.LogInformation("Embedded resource: {ResourceName}", name);
        }

        var appliedCount = 0;

        foreach (var resourceName in ScriptNames)
        {
            await using var stream = assembly.GetManifestResourceStream(resourceName);

            if (stream is null)
            {
                throw new InvalidOperationException(
                    $"Required RLS SQL resource was not found: {resourceName}{Environment.NewLine}" +
                    $"Available embedded resources:{Environment.NewLine}{string.Join(Environment.NewLine, availableResources)}");
            }

            using var reader = new StreamReader(stream);
            var sql = await reader.ReadToEndAsync(ct);

            try
            {
                _logger.LogInformation(
                    "Executing RLS script: {Script} (length={Length}, connection={Conn})",
                    resourceName,
                    sql.Length,
                    connection.ConnectionString?.Split(';')[0]);

                await using var cmd = new NpgsqlCommand(sql, connection);
                cmd.CommandTimeout = 60;
                await cmd.ExecuteNonQueryAsync(ct);

                appliedCount++;

                _logger.LogInformation("RLS script applied: {Script}", resourceName);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to apply RLS script: {Script}", resourceName);
                throw;
            }
        }

        if (appliedCount != ScriptNames.Length)
        {
            throw new InvalidOperationException(
                $"Expected to apply {ScriptNames.Length} RLS scripts, but applied {appliedCount}.");
        }

        _logger.LogInformation("Applied {Count} RLS scripts successfully.", appliedCount);

        await VerifyPolicyCoverageAsync(connection, ct);
    }

    /// <summary>
    /// Tables that carry no tenant or person data and are intentionally outside row-level security:
    /// the migration history is read and written by the owner only.
    /// </summary>
    private static readonly string[] UnenforcedTables = ["ops.__EFMigrationsHistory"];

    /// <summary>
    /// Every base table of every application schema must have row-level security enabled AND forced and at
    /// least one policy, or the apply fails: a table without a policy is open to the application login
    /// through the schema grants. The check scans the catalog, so a table added by a later migration cannot
    /// slip past by living in a schema nobody listed.
    /// </summary>
    private async Task VerifyPolicyCoverageAsync(NpgsqlConnection connection, CancellationToken ct)
    {
        const string sql = """
            SELECT n.nspname || '.' || c.relname || ': ' ||
                   CASE WHEN NOT c.relrowsecurity THEN 'RLS_DISABLED'
                        WHEN NOT c.relforcerowsecurity THEN 'RLS_NOT_FORCED'
                        ELSE 'NO_POLICY' END
            FROM pg_class c
            JOIN pg_namespace n ON n.oid = c.relnamespace
            WHERE c.relkind IN ('r', 'p')
              AND n.nspname NOT LIKE 'pg\_%'
              AND n.nspname NOT IN ('information_schema', 'public')
              AND (n.nspname || '.' || c.relname) <> ALL(@unenforced)
              AND (c.relrowsecurity = false
                   OR c.relforcerowsecurity = false
                   OR NOT EXISTS (
                       SELECT 1 FROM pg_policies p
                       WHERE p.schemaname = n.nspname AND p.tablename = c.relname))
            ORDER BY 1
            """;

        await using var cmd = new NpgsqlCommand(sql, connection);
        cmd.Parameters.AddWithValue("unenforced", UnenforcedTables);

        var issues = new List<string>();
        await using (var reader = await cmd.ExecuteReaderAsync(ct))
        {
            while (await reader.ReadAsync(ct))
            {
                issues.Add(reader.GetString(0));
            }
        }

        if (issues.Count > 0)
        {
            throw new InvalidOperationException(
                "RLS verification failed; every application table must have row-level security enabled, forced and a policy: " +
                string.Join(", ", issues));
        }

        _logger.LogInformation("RLS verification passed: every application table has forced row-level security and a policy.");
    }
}
