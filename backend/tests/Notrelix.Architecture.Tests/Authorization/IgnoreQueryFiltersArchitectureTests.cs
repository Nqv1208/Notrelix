namespace Notrelix.Architecture.Tests;

/// <summary>
/// Architecture tests auditing IgnoreQueryFilters() usage in production code.
/// Every IgnoreQueryFilters() call must be classified — no unmapped usage allowed.
/// </summary>
public class IgnoreQueryFiltersArchitectureTests
{
    private static string GetSolutionRoot()
    {
        var current = AppContext.BaseDirectory;
        while (current != null && !File.Exists(Path.Combine(current, "backend.slnx")))
        {
            current = Path.GetDirectoryName(current);
        }
        if (current == null)
            throw new DirectoryNotFoundException("Could not find backend.slnx root.");
        return current;
    }

    private static string[] GetProductionCsFiles()
    {
        var root = GetSolutionRoot();
        var srcPath = Path.Combine(root, "src");
        return Directory.GetFiles(srcPath, "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                     && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
            .ToArray();
    }

    private static List<(string File, int Line, string Method)> FindIgnoreQueryFiltersCalls(string[] files)
    {
        var results = new List<(string File, int Line, string Method)>();
        var pattern = new Regex(@"\.IgnoreQueryFilters\s*\(");

        foreach (var file in files)
        {
            var lines = File.ReadAllLines(file);
            for (var i = 0; i < lines.Length; i++)
            {
                if (pattern.IsMatch(lines[i]))
                {
                    var methodContext = ExtractMethodContext(lines, i);
                    results.Add((Path.GetRelativePath(GetSolutionRoot(), file), i + 1, methodContext));
                }
            }
        }

        return results;
    }

    private static string ExtractMethodContext(string[] lines, int lineIndex)
    {
        for (var i = lineIndex; i >= 0; i--)
        {
            var trimmed = lines[i].Trim();
            if (trimmed.StartsWith("public ") || trimmed.StartsWith("private ") ||
                trimmed.StartsWith("protected ") || trimmed.StartsWith("internal "))
            {
                var match = Regex.Match(trimmed, @"(?:async\s+)?(?:Task|void|ValueTask)\s+(\w+)");
                if (match.Success)
                    return match.Groups[1].Value;
            }
        }
        return "(unknown)";
    }

    private static readonly Dictionary<string, AllowlistEntry> IgnoreQueryFiltersAllowlist = new()
    {
        ["RestoreWorkspace.cs"] = new("RestoreWorkspace.cs", AllowlistClassification.Intentional,
            "Restore operation must see soft-deleted workspaces to restore them",
            "Keep as Intentional — restore requires IgnoreQueryFilters"),
        ["GetDeletedWorkspaces.cs"] = new("GetDeletedWorkspaces.cs", AllowlistClassification.Intentional,
            "The Recently deleted list reads soft-deleted workspaces; the Account, the caller as an active Owner and the 30-day window are explicit, and RLS shows a deleted workspace only to its Owner",
            "Keep as Intentional — the list of deleted workspaces must see soft-deleted rows"),
        ["WorkItemProjectionSourceService.cs"] = new("WorkItemProjectionSourceService.cs", AllowlistClassification.Intentional,
            "The reconcile asks which items went to the trash recently, so it must see soft-deleted rows; only ids leave, the Workspace is explicit and RLS still applies",
            "Keep as Intentional — a deletion time is only on a soft-deleted row"),
        ["GetDeletedSpaces.cs"] = new("GetDeletedSpaces.cs", AllowlistClassification.Intentional,
            "The deleted Spaces list reads soft-deleted rows; the Account, the Workspace and the 30-day window are explicit, and the request is authorized as ManageSpaces on the Workspace",
            "Keep as Intentional — the list of deleted Spaces must see soft-deleted rows"),
        ["RestoreSpace.cs"] = new("RestoreSpace.cs", AllowlistClassification.Intentional,
            "Restore operation must see soft-deleted spaces to restore them",
            "Keep as Intentional — restore requires IgnoreQueryFilters"),
        ["GetDeletedTeams.cs"] = new("GetDeletedTeams.cs", AllowlistClassification.Intentional,
            "The list of deleted Teams must see soft-deleted rows; workspace and account are re-applied explicitly and the read needs ManageTeams",
            "Keep as Intentional — the list of deleted Teams must see soft-deleted rows"),
        ["RestoreTeam.cs"] = new("RestoreTeam.cs", AllowlistClassification.Intentional,
            "Restore operation must see soft-deleted teams to restore them",
            "Keep as Intentional — restore requires IgnoreQueryFilters"),
        ["RestoreBoard.cs"] = new("RestoreBoard.cs", AllowlistClassification.Intentional,
            "Restore operation must see soft-deleted boards to restore them; tenant predicate re-applied explicitly (WM-V3-DEC-013)",
            "Keep as Intentional — restore requires IgnoreQueryFilters"),
        ["RevokeResourcePermissionCommand.cs"] = new("RevokeResourcePermissionCommand.cs", AllowlistClassification.Intentional,
            "A repeated revoke must find the already-removed entry to answer success; workspace, resource kind and resource id are re-applied explicitly, so an id of another resource stays NotFound",
            "Keep as Intentional — an idempotent revoke must see the soft-deleted permission"),
        ["WorkspaceMemberFacts.cs"] = new("WorkspaceMemberFacts.cs", AllowlistClassification.Intentional,
            "Whether the caller owns any Workspace of the Account is asked from an account request; pinned to the request's account and user id, live Workspaces only",
            "Keep as Intentional — the workspace filter of an account request would hide the caller's own rows"),
        ["CustomRoleHolderFacts.cs"] = new("CustomRoleHolderFacts.cs", AllowlistClassification.Intentional,
            "The caller's own custom role assignments across the Account's Workspaces, pinned to the request's account and user id",
            "Keep as Intentional — the workspace filter of an account request would hide the caller's own rows"),
        ["ListCustomRolesQuery.cs"] = new("ListCustomRolesQuery.cs", AllowlistClassification.Intentional,
            "A custom role is an Account definition and its assignments belong to workspaces, so the account-wide holder set is counted across every workspace; the account predicate is re-applied explicitly and RLS bounds the rows to the caller's account",
            "Keep as Intentional — the role's holders live in several workspaces and the workspace filter would hide them"),
        ["UpdateCustomRoleCommand.cs"] = new("UpdateCustomRoleCommand.cs", AllowlistClassification.Intentional,
            "A custom role is an Account definition and its assignments belong to workspaces, so the account-wide holder set is read to re-authorize every workspace holding the role; the account predicate is re-applied explicitly and RLS bounds the rows to the caller's account",
            "Keep as Intentional — the role's holders live in several workspaces and the workspace filter would hide them"),
        ["GetCustomRoleUsageQuery.cs"] = new("GetCustomRoleUsageQuery.cs", AllowlistClassification.Intentional,
            "A custom role is an Account definition and its assignments belong to workspaces, so the account-wide holder set is read to show which workspaces use the role; the account predicate is re-applied explicitly and RLS bounds the rows to the caller's account",
            "Keep as Intentional — the role's holders live in several workspaces and the workspace filter would hide them"),
        ["ArchiveCustomRoleCommand.cs"] = new("ArchiveCustomRoleCommand.cs", AllowlistClassification.Intentional,
            "A custom role is an Account definition and its assignments belong to workspaces, so the account-wide holder set is read to move every holder before the role is archived; the account predicate is re-applied explicitly and RLS bounds the rows to the caller's account",
            "Keep as Intentional — the role's holders live in several workspaces and the workspace filter would hide them"),
        ["ListBoardItemTrash.cs"] = new("ListBoardItemTrash.cs", AllowlistClassification.Intentional,
            "The trash lists soft-deleted board items of one board; tenant predicate re-applied explicitly (WM-V3-DEC-013)",
            "Keep as Intentional — the trash must see soft-deleted rows"),
        ["RestoreBoardItem.cs"] = new("RestoreBoardItem.cs", AllowlistClassification.Intentional,
            "Restore operation must see soft-deleted board items to restore them; tenant predicate re-applied explicitly (WM-V3-DEC-013)",
            "Keep as Intentional — restore requires IgnoreQueryFilters"),
        ["RestoreBoardView.cs"] = new("RestoreBoardView.cs", AllowlistClassification.Intentional,
            "Restore operation must see soft-deleted board views to restore them; tenant predicate re-applied explicitly (WM-V3-DEC-013)",
            "Keep as Intentional — restore requires IgnoreQueryFilters"),
        ["ChannelAccess.cs"] = new("ChannelAccess.cs", AllowlistClassification.Intentional,
            "Restoring a deleted chat channel must load the soft-deleted row; the account and the Workspace are applied explicitly and the manager rule runs on the loaded channel",
            "Keep as Intentional — restore requires IgnoreQueryFilters"),
        ["ListDeletedChannels.cs"] = new("ListDeletedChannels.cs", AllowlistClassification.Intentional,
            "The deleted-channels list reads soft-deleted channels of one Workspace inside the 30-day window; the account and the Workspace are applied explicitly and each row passes the delete rules before it is listed",
            "Keep as Intentional — the list must see soft-deleted rows"),
        ["RestoreForm.cs"] = new("RestoreForm.cs", AllowlistClassification.Intentional,
            "Restore operation must see soft-deleted forms to restore them; tenant predicate re-applied explicitly (WM-V3-DEC-013)",
            "Keep as Intentional — restore requires IgnoreQueryFilters"),
        ["RestoreApprovalRequest.cs"] = new("RestoreApprovalRequest.cs", AllowlistClassification.Intentional,
            "Restore operation must see soft-deleted approval requests to restore them; tenant predicate re-applied explicitly (WM-V3-DEC-013)",
            "Keep as Intentional — restore requires IgnoreQueryFilters"),
        ["RestoreSavedFilter.cs"] = new("RestoreSavedFilter.cs", AllowlistClassification.Intentional,
            "Restore operation must see soft-deleted saved filters to restore them; tenant predicate re-applied explicitly (WM-V3-DEC-013)",
            "Keep as Intentional — restore requires IgnoreQueryFilters"),
        ["StaleFieldGuard.cs"] = new("StaleFieldGuard.cs", AllowlistClassification.Intentional,
            "Names a soft-deleted field a stale client wrote to; the resolved account and workspace are applied explicitly",
            "Keep as Intentional — the read must see soft-deleted rows"),
        ["GetBoardItem.cs"] = new("GetBoardItem.cs", AllowlistClassification.Intentional,
            "Names who deleted an item the caller already reads the board of; only the deleted row's deleter is read and the resolved account and workspace are applied explicitly",
            "Keep as Intentional — the read must see soft-deleted rows"),
        ["ListDeletedBoards.cs"] = new("ListDeletedBoards.cs", AllowlistClassification.Intentional,
            "The board trash lists soft-deleted boards of one workspace; the resolved tenant scope is applied explicitly",
            "Keep as Intentional — the read must see soft-deleted rows"),
        ["DeleteBoard.cs"] = new("DeleteBoard.cs", AllowlistClassification.Intentional,
            "A delete of an already deleted board is a no-op, so the delete must reach soft-deleted rows; the resolved scope is applied explicitly",
            "Keep as Intentional — the read must see soft-deleted rows"),
        ["ListDeletedBoardFields.cs"] = new("ListDeletedBoardFields.cs", AllowlistClassification.Intentional,
            "The field trash lists soft-deleted fields of one board; the resolved tenant scope is applied explicitly",
            "Keep as Intentional — the read must see soft-deleted rows"),
        ["RestoreBoardField.cs"] = new("RestoreBoardField.cs", AllowlistClassification.Intentional,
            "Restore operation must see soft-deleted fields to restore them; the resolved tenant scope is applied explicitly",
            "Keep as Intentional — the read must see soft-deleted rows"),
        ["AutomationActivityFactsAdapter.cs"] = new("AutomationActivityFactsAdapter.cs", AllowlistClassification.Intentional,
            "A deleted automation rule keeps its name in the history of what it changed; the execution it joins from is already scoped to the Workspace",
            "Keep as Intentional — the read must see soft-deleted rows"),
        ["RestorePageVersion.cs"] = new("RestorePageVersion.cs", AllowlistClassification.Intentional,
            "Restoring a page version must see the page's soft-deleted blocks to bring back one deleted since the entry; the page, account and workspace predicates are re-applied explicitly",
            "Keep as Intentional — restore requires IgnoreQueryFilters"),
        ["ProjectCollabDocument.cs"] = new("ProjectCollabDocument.cs", AllowlistClassification.Intentional,
            "Writing a live page's rows must see its soft-deleted blocks, since undo brings one back under its own id, and must know an id another page holds; the page, account and workspace predicates are re-applied explicitly",
            "Keep as Intentional — the read must see soft-deleted rows"),
        ["CommentTombstoneReader.cs"] = new("CommentTombstoneReader.cs", AllowlistClassification.Intentional,
            "A deleted comment with a live reply stays in the thread as a tombstone; the read is bounded to one target the caller may view and the live-reply check is explicit",
            "Keep as Intentional — the tombstone must see soft-deleted rows"),
        ["PageSubtreeStore.cs"] = new("PageSubtreeStore.cs", AllowlistClassification.Intentional,
            "The page ancestry and depth walks must pass through deleted pages: a deleted page still sits in the chain between a page and the ancestors above it, so cycle and nesting checks that stopped at it would be blind; account and workspace predicates are re-applied explicitly",
            "Keep as Intentional — tree checks need the deleted rows of the chain"),
        ["ApplicationDbContextInitialiser.cs"] = new("ApplicationDbContextInitialiser.cs", AllowlistClassification.SystemCommand,
            "Database seed/reset must clear all tables regardless of query filters",
            "Keep as SystemCommand — infrastructure maintenance operation"),
        ["WorkspaceAccessResolver.cs"] = new("WorkspaceAccessResolver.cs", AllowlistClassification.InfrastructureBootstrap,
            "Bootstrap resolver bypasses EF query filter to resolve tenant before RLS context is set",
            "Keep as InfrastructureBootstrap — resolver runs before RLS session is established"),
        ["TenantBootstrapStore.cs"] = new("TenantBootstrapStore.cs", AllowlistClassification.InfrastructureBootstrap,
            "Tenant bootstrap store bypasses EF query filter to resolve workspace before RLS context is set",
            "Keep as InfrastructureBootstrap — store runs before RLS session is established"),

        ["ResourceLocator.cs"] = new("ResourceLocator.cs", AllowlistClassification.InfrastructureBootstrap,
            "Resource locator bypasses EF query filter to resolve resource tenant context before RLS is set",
            "Keep as InfrastructureBootstrap — resolver runs before RLS session is established"),

        ["InvitationTokenScope.cs"] = new("InvitationTokenScope.cs", AllowlistClassification.InfrastructureBootstrap,
            "Invitation-token requests carry only the one-time secret: the invitation is located by the hash of the secret across tenants, then the request adopts that invitation's own Account and Workspace scope",
            "Keep as InfrastructureBootstrap — token locator runs before a tenant scope exists (same pattern as CalendarWebhookBindingResolver)"),
        ["PublicFormScope.cs"] = new("PublicFormScope.cs", AllowlistClassification.InfrastructureBootstrap,
            "An anonymous visitor holds only a form's public key, so the form is located by it before any tenant is known and the tenant adopted from the form; the key, Published status and not-deleted are explicit in the query, and under the database scope (RLS 034) the policy limits the read to the one form the database itself bound",
            "Keep as InfrastructureBootstrap — locator runs before a tenant scope exists (same pattern as InvitationTokenScope)"),
        ["PublicShareLinkFacts.cs"] = new("PublicShareLinkFacts.cs", AllowlistClassification.InfrastructureBootstrap,
            "An anonymous visitor holds only a public page link token, so the link is located by the digest of the token across tenants before any tenant is known; the digest, Public access mode, Active status, expiry and documents.page kind are explicit in the query. Only used where the host sets no database session context; under it RLS 037 derives the same binding",
            "Keep as InfrastructureBootstrap — locator runs before a tenant scope exists (same pattern as InvitationTokenScope)"),
        ["InviteeInvitations.cs"] = new("InviteeInvitations.cs", AllowlistClassification.Intentional,
            "The invitee's own invitations are read by Global requests (the invited workspace is not known until the invitation is read), so the tenant query filter would hide every row; the invitee database policy (RLS 025) limits the read to pending invitations addressed to the person's confirmed email and the stored address is repeated in the query",
            "Keep as Intentional — invitee reads cannot carry a tenant scope; same pattern as InvitationTokenScope"),
        ["CalendarWebhookBindingResolver.cs"] = new("CalendarWebhookBindingResolver.cs", AllowlistClassification.InfrastructureBootstrap,
            "Webhook binding resolver bypasses EF query filter to resolve the owning calendar binding across tenant boundaries before the derived tenant can be adopted",
            "Keep as InfrastructureBootstrap — resolver runs before RLS session is established (same pattern as ResourceLocator)"),

        ["PostgresPageAuthorizationFacts.cs"] = new("PostgresPageAuthorizationFacts.cs", AllowlistClassification.InfrastructureBootstrap,
            "Documents-owned page authorization facts must see deleted/archived pages so the engine can resolve NotFound instead of exposing them as live resources",
            "Keep as InfrastructureBootstrap — facts resolution runs before RLS session is established"),
        ["BoardChildAuthorizationFactsAdapter.cs"] = new("BoardChildAuthorizationFactsAdapter.cs", AllowlistClassification.Intentional,
            "Work Management-owned Board-child relation for the access facts (GOV-033) must resolve soft-deleted children so restore flows are decided on their Board, exactly as the resource locator locates them; it reads only the parent Board id by primary key within the request's tenant session, and the Board's own lifecycle is decided by the access facts",
            "Keep as Intentional — restore flows resolve deleted children (same pattern as ResourceLocator)"),
        ["EmailTemplateMaterialization.cs"] = new("EmailTemplateMaterialization.cs", AllowlistClassification.Intentional,
            "Email template materialization bypasses EF query filter to resolve templates across tenant boundaries",
            "Keep as Intentional — cross-tenant template resolution"),
        ["EmailVerificationTokenIssuer.cs"] = new("EmailVerificationTokenIssuer.cs", AllowlistClassification.Intentional,
            "Token issuer bypasses EF query filter to revoke prior tokens across tenant boundaries",
            "Keep as Intentional — cross-tenant token revocation"),
        ["ActiveVerificationTokenLocker.cs"] = new("ActiveVerificationTokenLocker.cs", AllowlistClassification.Intentional,
            "Token locker bypasses EF query filter to lock active verification tokens across tenant boundaries",
            "Keep as Intentional — cross-tenant token locking"),
        ["WorkspaceOwnerUpdateLocker.cs"] = new("WorkspaceOwnerUpdateLocker.cs", AllowlistClassification.Intentional,
            "Workspace locker bypasses EF query filter and status filter is encoded in raw SQL to take SELECT ... FOR UPDATE on the active workspace row; the row lock is held for the owning request transaction to serialize owner-affecting membership operations",
            "Keep as Intentional — PostgreSQL row-lock serialization for last-owner invariants"),
        ["PostgresAttachmentReaperStore.cs"] = new("PostgresAttachmentReaperStore.cs", AllowlistClassification.Intentional,
            "The attachment object reaper must see soft-deleted attachments (the purge target) and runs under the explicit system/worker context with the RLS worker scope; it reads and updates only collab.attachments and never serves a request",
            "Keep as Intentional — retention purge of soft-deleted attachment objects needs the soft-delete filter bypassed"),
        ["GetMyWorkspaces.cs"] = new("GetMyWorkspaces.cs", AllowlistClassification.Intentional,
            "A global-scope read of the principal's own memberships: the EF tenant filter of the workspace-scoped sets keys on the request Workspace, which a global request does not have, so it would hide every row. The subject is fixed to the authenticated principal and the soft-delete conditions are stated explicitly",
            "Keep as Intentional — account-level list across the caller's own Workspaces"),
        ["GetAccountWorkspaces.cs"] = new("GetAccountWorkspaces.cs", AllowlistClassification.Intentional,
            "An Account-scope read of the principal's own memberships: the EF tenant filter of the workspace-scoped sets keys on the request Workspace, which an Account request does not have, so it would hide every member row. The Account, the authenticated principal as an active member and the soft-delete condition are stated explicitly, and the list shows only workspaces the caller belongs to",
            "Keep as Intentional — Account list of the caller's own Workspaces"),
        ["GetUserWorkspaces.cs"] = new("GetUserWorkspaces.cs", AllowlistClassification.Intentional,
            "A global-scope read of the principal's own memberships (no request Workspace, so the EF tenant filter would hide every row); the subject is the authenticated principal and the soft-delete condition is explicit",
            "Keep as Intentional — account-level list across the caller's own Workspaces"),
        ["IdentityBootstrapReadAdapter.cs"] = new("IdentityBootstrapReadAdapter.cs", AllowlistClassification.Intentional,
            "The sign-in bootstrap is a global request (no request Workspace); the EF tenant filter would hide every membership. The subject is the authenticated user and the soft-delete condition is explicit",
            "Keep as Intentional — bootstrap lists the caller's own Workspaces"),
        ["AvatarAudienceReadAdapter.cs"] = new("AvatarAudienceReadAdapter.cs", AllowlistClassification.Intentional,
            "A global-scope audience check for a profile photo: both sides are fixed to the authenticated viewer and the requested owner, only active memberships count, and the EF tenant filter (request Workspace) would otherwise hide every row",
            "Keep as Intentional — shared-workspace fact across Workspaces for a global request"),
        ["PostgresAvatarReaperStore.cs"] = new("PostgresAvatarReaperStore.cs", AllowlistClassification.Intentional,
            "The avatar object reaper must count a soft-deleted user as still referencing its photo (a restored user keeps the photo) before it removes unreferenced objects; it runs under the explicit system/worker context with the RLS worker scope, reads only identity.users.avatar_storage_key and never serves a request",
            "Keep as Intentional — orphan sweep must see soft-deleted user rows"),
    };

    [Fact]
    public void IgnoreQueryFiltersUsage_ShouldBeClassified()
    {
        var files = GetProductionCsFiles();
        var calls = FindIgnoreQueryFiltersCalls(files);

        var violations = new List<string>();

        foreach (var (file, line, method) in calls)
        {
            var fileName = Path.GetFileName(file);
            if (!IgnoreQueryFiltersAllowlist.ContainsKey(fileName))
            {
                violations.Add($"{file}:{line} — method {method} — unclassified IgnoreQueryFilters() call");
            }
        }

        violations.Should().BeEmpty(
            $"All IgnoreQueryFilters() calls in production code must be classified in IgnoreQueryFiltersAllowlist. " +
            $"Add new entries with AllowlistClassification and reason. " +
            $"Violations: {string.Join("; ", violations)}");
    }

    [Fact]
    public void IgnoreQueryFiltersAllowlist_ShouldHaveNoDuplicateEntries()
    {
        var duplicates = IgnoreQueryFiltersAllowlist.Keys
            .GroupBy(k => k)
            .Where(g => g.Count() > 1)
            .Select(g => g.Key)
            .ToList();

        duplicates.Should().BeEmpty(
            $"IgnoreQueryFiltersAllowlist must not contain duplicate entries. Duplicates: {string.Join(", ", duplicates)}");
    }

    [Fact]
    public void IgnoreQueryFiltersAllowlist_ShouldHaveNoFalsePositiveClassifications()
    {
        var falsePositives = IgnoreQueryFiltersAllowlist.Values
            .Where(e => e.Classification == AllowlistClassification.FalsePositive)
            .Select(e => e.RequestTypeName)
            .ToList();

        falsePositives.Should().BeEmpty(
            $"IgnoreQueryFiltersAllowlist must not contain FalsePositive entries. " +
            $"If an IgnoreQueryFilters() call is truly a false positive, remove it from production code instead. " +
            $"FalsePositives: {string.Join(", ", falsePositives)}");
    }
}
