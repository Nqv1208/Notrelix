namespace Notrelix.Architecture.Tests.InfrastructureLayer;

public class RawSqlArchitectureTests
{
    private static readonly HashSet<string> AllowedRawSqlUsages = new(StringComparer.OrdinalIgnoreCase)
    {
        // Reason: applies PostgreSQL RLS session variables
        "src/Notrelix.Infrastructure/Data/Rls/RlsSessionContext.cs",

        // Reason: sets READ ONLY transaction mode for read-scoped requests
        "src/Notrelix.Infrastructure/Data/EfRequestDataSession.cs",

        // Reason: atomic first-use seed for workspace feature usage with
        // INSERT ... SELECT ... ON CONFLICT (relies on PostgreSQL unique-scope
        // semantics that EF cannot express)
        "src/Notrelix.Infrastructure/Data/ApplicationDbContext.BillingCapacity.cs",

        // Reason: the daily usage rollup adds to a stored count with INSERT ... ON CONFLICT DO UPDATE, one atomic
        // statement per table, so two consumers on the same workspace day cannot lose an update
        "src/Notrelix.Infrastructure/Data/Analytics/UsageRollupWriter.cs",

        // Reason: placement projection writer order via pg_advisory_xact_lock (shared per workspace, exclusive per item;
        // exclusive per workspace for a rebuild); EF has no advisory-lock API
        "src/Notrelix.Infrastructure/Data/Analytics/PostgresPlacementProjectionLock.cs",

        // Reason: Account administration calls the owner-defined functions of 039_account_membership_entry.sql (member
        // directory, invitation claim, domain auto-join) and takes the Account owner-set row lock (SELECT ... FOR UPDATE)
        "src/Notrelix.Infrastructure/Accounts/Admin/AccountAdminStore.cs",

        // Reason: the access grant is written and revoked through the owner-defined ops.upsert_access_grant /
        // ops.revoke_access_grant functions (the application role has no grant write policy)
        "src/Notrelix.Infrastructure/Data/Authz/AccessGrantProjectionService.cs",

        // Reason: the tenantless and tenant security event row is written through the owner-defined
        // insert-only ops.record_security_event function
        "src/Notrelix.Infrastructure/Data/Audit/SecurityAuditSink.cs",

        // Reason: the provider customer reference is read and stored through the owner-defined
        // ops.find_billing_customer / ops.store_billing_customer functions (migration 040; the application role has no write)
        "src/Notrelix.Infrastructure/Billing/Provisioning/BoundedBillingCustomerStore.cs",

        // Reason: a contact-sales request is stored through the owner-defined ops.record_sales_request function
        // (migration 042; the application role has no write on billing.sales_requests)
        "src/Notrelix.Infrastructure/Billing/Sales/BoundedSalesRequestStore.cs",

        // Reason: the provider webhook receipt is stored through the owner-defined ops.record_billing_webhook_receipt
        // function (migration 040; the application role has no write on billing_events)
        "src/Notrelix.Infrastructure/Billing/Webhooks/BoundedBillingWebhookReceiptStore.cs",

        // Reason: claim outbox messages with SKIP LOCKED
        "src/Notrelix.Infrastructure/BackgroundJobs/OutboxDispatcher.cs",

        // Reason: delete Board access-change rows past retention_until in bounded batches, claimed with
        // FOR UPDATE SKIP LOCKED so several instances can sweep at once (off by default)
        "src/Notrelix.Infrastructure/BackgroundJobs/ResourceAccessChangeRetention.cs",
        
        // Reason: claim outbox messages with SKIP LOCKED
        "src/Notrelix.Infrastructure/BackgroundJobs/EmailDispatcher.cs",
        
        // Reason: query permission version with MAX(updated_at)
        "src/Notrelix.Infrastructure/Governance/Services/PermissionVersionProvider.cs",

        // Reason: lock active verification tokens with FromSqlInterpolated
        "src/Notrelix.Infrastructure/Identity/Services/ActiveVerificationTokenLocker.cs",

        // Reason: serialize owner-affecting workspace membership ops with
        // SELECT ... FOR UPDATE on the workspace row (PostgreSQL row lock)
        "src/Notrelix.Infrastructure/Workspaces/Members/WorkspaceOwnerUpdateLocker.cs",
        // WX-BE-001/002: transaction-scoped advisory lock (pg_advisory_xact_lock)
        // serializing one member's navigation writes (recents trim, pin cap)
        // inside the request transaction.
        "src/Notrelix.Infrastructure/Workspaces/Navigation/WorkspaceNavigationStore.cs",
        // WM-V3-ORDER-001: transaction-scoped advisory lock (pg_advisory_xact_lock)
        // serializing one Work ordering scope inside the request transaction.
        "src/Notrelix.Infrastructure/Data/WorkManagement/PostgresWorkOrderingScopeLock.cs",
        // Documents: transaction-scoped advisory locks (pg_advisory_xact_lock) serializing the block
        // writes of one page and the page-tree shape writes of one workspace inside the request transaction.
        "src/Notrelix.Infrastructure/Documents/Blocks/PostgresPageBlockWriteLock.cs",
        "src/Notrelix.Infrastructure/Documents/Collab/PostgresPageCollabWriteLock.cs",
        "src/Notrelix.Infrastructure/Documents/Pages/PageSubtreeStore.cs",
        // Attachment cap: transaction-scoped advisory lock (pg_advisory_xact_lock)
        // taken only at the commit point of an attachment upload/link, serializing
        // the per-item cap recount with the row insert inside the request transaction.
        "src/Notrelix.Infrastructure/Data/Collaboration/PostgresAttachmentTargetLock.cs",
        // Reaction write lock: transaction-scoped advisory lock (pg_advisory_xact_lock) keyed on one
        // comment, person and emoji, taken before the existence check so a concurrent duplicate add is a no-op.
        "src/Notrelix.Infrastructure/Data/Collaboration/PostgresReactionWriteLock.cs",
        // Watcher write lock: transaction-scoped advisory lock (pg_advisory_xact_lock) keyed on one
        // person and target, taken before the existence check so a concurrent duplicate follow is a no-op.
        "src/Notrelix.Infrastructure/Data/Collaboration/PostgresWatcherWriteLock.cs",
        // Attachment object reaper: FOR UPDATE SKIP LOCKED claim of purge-due
        // soft-deleted rows and a try-advisory sweep claim, under the system context.
        "src/Notrelix.Infrastructure/BackgroundJobs/PostgresAttachmentReaperStore.cs",
        // Avatar object reaper: try-advisory sweep claim under the system context.
        "src/Notrelix.Infrastructure/BackgroundJobs/PostgresAvatarReaperStore.cs",
        // Security activity retention: bounded DELETE ... FOR UPDATE SKIP LOCKED sweep of
        // identity.user_security_activity under the system context.
        "src/Notrelix.Infrastructure/BackgroundJobs/SecurityActivityRetention.cs",
        // Reporting snapshot retention: bounded DELETE ... FOR UPDATE SKIP LOCKED of old
        // reporting.reporting_snapshots under the system context, all parameters.
        "src/Notrelix.Infrastructure/BackgroundJobs/ReportingSnapshotRetention.cs",
        // Automation run history retention: bounded DELETE ... FOR UPDATE SKIP LOCKED of finished
        // automation.automation_executions (and their steps) under the system context, all parameters.
        "src/Notrelix.Infrastructure/BackgroundJobs/AutomationHistoryRetention.cs",
        "src/Notrelix.Infrastructure/BackgroundJobs/NotificationRetention.cs",
        "src/Notrelix.Infrastructure/BackgroundJobs/DeletedPagePurge.cs",
        // Onboarding draft sweep: bounded DELETE ... FOR UPDATE SKIP LOCKED of expired
        // workspace.onboarding_drafts rows under the system context.
        "src/Notrelix.Infrastructure/BackgroundJobs/OnboardingDraftSweep.cs",
        // Deleted workspace purge: DELETE ... WHERE workspace_id for each table the catalog lists, the
        // identifier quoted by format('%I'), under the system context; the claim is FOR UPDATE SKIP LOCKED.
        "src/Notrelix.Infrastructure/BackgroundJobs/DeletedWorkspacePurge.cs",
        // Deleted Space purge: DELETE of the Space, its members and closure rows by id under the
        // system context, all parameters; the claim is FOR UPDATE SKIP LOCKED.
        "src/Notrelix.Infrastructure/BackgroundJobs/DeletedSpacePurge.cs",
        // Deleted board purge: DELETE ... WHERE for each table the catalog plan lists, the identifiers quoted by
        // format('%I') and the board id a parameter, under the system context; the claim is FOR UPDATE SKIP LOCKED.
        "src/Notrelix.Infrastructure/BackgroundJobs/DeletedBoardPurge.cs",
        // Deleted chat space purge: DELETE ... WHERE for each chat table the catalog plan lists, identifiers quoted by
        // format('%I') and the space id a parameter, under the system context; the claim is FOR UPDATE SKIP LOCKED.
        "src/Notrelix.Infrastructure/BackgroundJobs/DeletedChatSpacePurge.cs",
        // Collaboration target purge (L25): parameterised DELETEs of one target kind's comments, reactions,
        // mentions, watchers, read states and pending uploads, called by the purge jobs in their own transaction.
        "src/Notrelix.Infrastructure/CrossContext/Collaboration/Purge/PostgresCollaborationTargetPurge.cs",
        // Reserves a Board's Item keys with one row-locking UPDATE ... RETURNING
        // on work.boards inside the request transaction (EF cannot express it
        // without loading and versioning the Board aggregate).
        "src/Notrelix.Infrastructure/Data/WorkManagement/PostgresBoardItemKeyAllocator.cs",
        // Records that a member opened an Item: one throttled upsert into work.board_item_views inside the
        // request transaction (EF cannot express the conditional ON CONFLICT update).
        "src/Notrelix.Infrastructure/Data/WorkManagement/PostgresBoardItemViews.cs",
        // ADR-009: transaction-scoped advisory lock (pg_advisory_xact_lock)
        // serializing one Workspace's Space hierarchy writes (create/move/rename/
        // restore) so ancestry, sibling and closure reads cannot interleave.
        "src/Notrelix.Infrastructure/Workspaces/Spaces/SpaceStore.cs",
        // Billing seat admission: transaction-scoped advisory lock (pg_advisory_xact_lock) keyed by a hash
        // of the account id (a parameterized key, no user input) serializing the last-seat check and the
        // membership insert of one account inside the request transaction.
        "src/Notrelix.Infrastructure/Billing/BillingUsageReader.cs",
        // Chat read boundaries (CHT-009): one UPDATE per request on the caller's membership rows, with GREATEST so a
        // boundary never moves backwards under concurrent requests. The row lock of the UPDATE serializes them.
        "src/Notrelix.Infrastructure/Data/Chat/ChatReadStateStore.cs",
        // Ordered delivery: the per-consumer stream cursor is a conditional upsert (GREATEST on conflict), a parked event an
        // insert that must not fail on a duplicate, and the gap timeout one UPDATE; all parameterised, worker login only.
        "src/Notrelix.Infrastructure/Data/Messaging/PostgresOrderedStreamStore.cs",
        // Ordered streams: one call to the owner-defined ops.next_stream_versions per stream and save (the application role has no
        // access to messaging.stream_sequences), inside the producing transaction.
        "src/Notrelix.Infrastructure/Data/Messaging/StreamVersionAllocator.cs",
    };

    [Fact]
    public void ExecuteSqlRaw_MustOnlyBeUsedInAllowlist()
    {
        var infrastructurePath = Path.Combine(FindProjectRoot(), "src", "Notrelix.Infrastructure");
        var files = Directory.GetFiles(infrastructurePath, "*.cs", SearchOption.AllDirectories);
        var violations = new List<string>();

        foreach (var file in files)
        {
            var content = File.ReadAllText(file);
            var relativePath = Path.GetRelativePath(FindProjectRoot(), file).Replace('\\', '/');

            // Check cả sync và async variants
            if ((content.Contains("ExecuteSqlRaw(") || content.Contains("ExecuteSqlRawAsync(")) &&
                !AllowedRawSqlUsages.Contains(relativePath))
            {
                violations.Add(relativePath);
            }
        }

        violations.Should().BeEmpty(
            $"ExecuteSqlRaw/ExecuteSqlRawAsync must only be used in allowlisted infrastructure files. " +
            $"Violations: {string.Join(", ", violations)}");
    }

    [Fact]
    public void ExecuteSqlInterpolated_MustOnlyBeUsedInAllowlist()
    {
        var infrastructurePath = Path.Combine(FindProjectRoot(), "src", "Notrelix.Infrastructure");
        var files = Directory.GetFiles(infrastructurePath, "*.cs", SearchOption.AllDirectories);
        var violations = new List<string>();

        foreach (var file in files)
        {
            var content = File.ReadAllText(file);
            var relativePath = Path.GetRelativePath(FindProjectRoot(), file).Replace('\\', '/');

            // Check cả sync và async variants
            if ((content.Contains("ExecuteSqlInterpolated(") || content.Contains("ExecuteSqlInterpolatedAsync(")) &&
                !AllowedRawSqlUsages.Contains(relativePath))
            {
                violations.Add(relativePath);
            }
        }

        violations.Should().BeEmpty(
            $"ExecuteSqlInterpolated/ExecuteSqlInterpolatedAsync must only be used in allowlisted infrastructure files. " +
            $"Violations: {string.Join(", ", violations)}");
    }

    [Fact]
    public void FromSqlRaw_MustOnlyBeUsedInAllowlist()
    {
        var infrastructurePath = Path.Combine(FindProjectRoot(), "src", "Notrelix.Infrastructure");
        var files = Directory.GetFiles(infrastructurePath, "*.cs", SearchOption.AllDirectories);
        var violations = new List<string>();

        foreach (var file in files)
        {
            var content = File.ReadAllText(file);
            var relativePath = Path.GetRelativePath(FindProjectRoot(), file).Replace('\\', '/');

            if (content.Contains("FromSqlRaw(") &&
                !AllowedRawSqlUsages.Contains(relativePath))
            {
                violations.Add(relativePath);
            }
        }

        violations.Should().BeEmpty(
            $"FromSqlRaw() must only be used in allowlisted infrastructure files. " +
            $"Violations: {string.Join(", ", violations)}");
    }

    [Fact]
    public void FromSqlInterpolated_MustOnlyBeUsedInAllowlist()
    {
        var infrastructurePath = Path.Combine(FindProjectRoot(), "src", "Notrelix.Infrastructure");
        var files = Directory.GetFiles(infrastructurePath, "*.cs", SearchOption.AllDirectories);
        var violations = new List<string>();

        foreach (var file in files)
        {
            var content = File.ReadAllText(file);
            var relativePath = Path.GetRelativePath(FindProjectRoot(), file).Replace('\\', '/');

            if (content.Contains("FromSqlInterpolated(") &&
                !AllowedRawSqlUsages.Contains(relativePath))
            {
                violations.Add(relativePath);
            }
        }

        violations.Should().BeEmpty(
            $"FromSqlInterpolated() must only be used in allowlisted infrastructure files. " +
            $"Violations: {string.Join(", ", violations)}");
    }

    [Fact]
    public void SqlQueryRaw_MustOnlyBeUsedInAllowlist()
    {
        var infrastructurePath = Path.Combine(FindProjectRoot(), "src", "Notrelix.Infrastructure");
        var files = Directory.GetFiles(infrastructurePath, "*.cs", SearchOption.AllDirectories);
        var violations = new List<string>();

        foreach (var file in files)
        {
            var content = File.ReadAllText(file);
            var relativePath = Path.GetRelativePath(FindProjectRoot(), file).Replace('\\', '/');

            if (content.Contains("SqlQueryRaw(") &&
                !AllowedRawSqlUsages.Contains(relativePath))
            {
                violations.Add(relativePath);
            }
        }

        violations.Should().BeEmpty(
            $"SqlQueryRaw() must only be used in allowlisted infrastructure files. " +
            $"Violations: {string.Join(", ", violations)}");
    }

    [Fact]
    public void SqlQueryInterpolated_MustOnlyBeUsedInAllowlist()
    {
        var infrastructurePath = Path.Combine(FindProjectRoot(), "src", "Notrelix.Infrastructure");
        var files = Directory.GetFiles(infrastructurePath, "*.cs", SearchOption.AllDirectories);
        var violations = new List<string>();

        foreach (var file in files)
        {
            var content = File.ReadAllText(file);
            var relativePath = Path.GetRelativePath(FindProjectRoot(), file).Replace('\\', '/');

            if (content.Contains("SqlQueryInterpolated(") &&
                !AllowedRawSqlUsages.Contains(relativePath))
            {
                violations.Add(relativePath);
            }
        }

        violations.Should().BeEmpty(
            $"SqlQueryInterpolated() must only be used in allowlisted infrastructure files. " +
            $"Violations: {string.Join(", ", violations)}");
    }

    private static string FindProjectRoot()
    {
        var dir = Directory.GetCurrentDirectory();
        while (dir is not null && !File.Exists(Path.Combine(dir, "backend.slnx")))
            dir = Directory.GetParent(dir)?.FullName;
        return dir ?? throw new InvalidOperationException("Could not find project root");
    }
}
