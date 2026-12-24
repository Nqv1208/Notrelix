using global::Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Accounts.Public.Membership;
using Notrelix.Application.Features.Billing.Public.Seats;
using Notrelix.Application.Features.Governance.Public.Access;
using Notrelix.Application.Features.Workspaces.Abstractions;
using Notrelix.Application.Features.Workspaces.Audit;
using Notrelix.Application.Features.Workspaces.Invitations.Commands.AcceptInvitation;
using Notrelix.Application.Features.Workspaces.Members.Services;

namespace Notrelix.Application.Features.Workspaces.Invitations.Services;

/// <summary>
/// The acceptance rules of a Workspace invitation for an already identified user (WSP-009, WSP-026):
/// every check that can reject runs before the first mutation, the membership, the guest resource
/// entry and the initial Team/Space entries are applied together, and a repeat acceptance by the
/// same user is a safe no-op. Callers own the request transaction and the identity of the user.
/// </summary>
public sealed class InvitationAcceptanceService
{
    private readonly IWorkspaceDbContext _workspaceContext;
    private readonly IAccountMembershipActions _accountMembershipActions;
    private readonly IAccountMembershipFacts _accountMembershipFacts;
    private readonly IWorkspaceGrantProjectionService _grantProjection;
    private readonly InvitationInitialEntries _initialEntries;
    private readonly IGuestResourceAccessActions _guestResourceAccess;
    private readonly IAuditService _auditService;
    private readonly IBillingSeatGate _seatGate;

    public InvitationAcceptanceService(
        IWorkspaceDbContext workspaceContext,
        IAccountMembershipActions accountMembershipActions,
        IAccountMembershipFacts accountMembershipFacts,
        IWorkspaceGrantProjectionService grantProjection,
        InvitationInitialEntries initialEntries,
        IGuestResourceAccessActions guestResourceAccess,
        IAuditService auditService,
        IBillingSeatGate seatGate)
    {
        _seatGate = seatGate;
        _workspaceContext = workspaceContext;
        _accountMembershipActions = accountMembershipActions;
        _accountMembershipFacts = accountMembershipFacts;
        _grantProjection = grantProjection;
        _initialEntries = initialEntries;
        _guestResourceAccess = guestResourceAccess;
        _auditService = auditService;
    }

    public async Task<Result<AcceptInvitationResultDto>> AcceptAsync(
        WorkspaceInvitation invitation,
        Guid userId,
        string userEmail,
        DateTimeOffset now,
        CancellationToken ct,
        Func<CancellationToken, Task>? onAddressProven = null)
    {
        if (now >= invitation.ExpiresAt)
            return Result<AcceptInvitationResultDto>.Failure(
                "This invitation has expired.");

        if (invitation.Status != WorkspaceInvitationStatus.Pending)
            return Result<AcceptInvitationResultDto>.Failure(
                "This invitation is no longer valid.");

        var currentEmail = NormalizeEmail(userEmail);
        var invitedEmail = NormalizeEmail(invitation.Email);

        if (currentEmail != invitedEmail)
            return Result<AcceptInvitationResultDto>.Failure(
                "This invitation belongs to a different email address.");

        var workspace = await _workspaceContext.Workspaces.AsNoTracking()
            .FirstOrDefaultAsync(w => w.Id == invitation.WorkspaceId, ct);

        if (workspace is null)
            throw new NotFoundException(nameof(Workspace), invitation.WorkspaceId);

        if (workspace.Status != WorkspaceStatus.Active)
            return Result<AcceptInvitationResultDto>.Failure(
                "Cannot accept invitation for an inactive workspace.");

        // AllowGuestInvites is read at acceptance too: an invitation issued while it was on cannot bring a Guest in once it
        // is off. Thrown before any mutation, so the Guest gets no membership and no entry and the invitation stays Pending
        // (it works again if the setting comes back on, and its issuer or an admin can still revoke it).
        if ((invitation.Role.IntroducesGuest() || invitation.IsResourceInvitation) && !workspace.Settings.AllowGuestInvites)
            throw new ForbiddenException(
                "Guest invitations are turned off for this workspace.", AccessDenialCodes.GuestInvitesOff);

        var accountAdmission = await _accountMembershipFacts.GetAdmissionAsync(
            workspace.AccountId, ct);

        if (accountAdmission is null)
            return Result<AcceptInvitationResultDto>.Failure(
                "Account was not found.");

        if (!accountAdmission.CanAdmitMember)
            return Result<AcceptInvitationResultDto>.Failure(
                "Cannot accept invitation for an inactive account.");

        var existingMember = await _workspaceContext.WorkspaceMembers
            .FirstOrDefaultAsync(m =>
                m.WorkspaceId == invitation.WorkspaceId &&
                m.UserId == userId, ct);

        var hasExtras = invitation.IsResourceInvitation || invitation.InitialEntries.Count > 0;

        // WSP-009 / WSP-026: every check that can reject runs BEFORE the first
        // mutation. A Failure result is still committed by the data session, so
        // only an exception (or an earlier return) leaves state unchanged.
        // An invitation never overrides an admin's suspension. A removed member returns only through a
        // plain invitation: one that carries entries or a resource entry is refused for them as before.
        if (existingMember is { Status: WorkspaceMemberStatus.Suspended }
            || (hasExtras && existingMember is { Status: not WorkspaceMemberStatus.Active }))
            return Result<AcceptInvitationResultDto>.Failure(
                "Your membership in this workspace is not active.");

        // Billing owns the seat decision: a new membership, or a removed member returning, takes a Member or
        // Guest seat of the account's plan unless the person already holds that seat in another workspace.
        // The gate is required, never optional: an acceptance that cannot ask Billing must not admit (LD-08).
        if ((existingMember is null || existingMember.Status == WorkspaceMemberStatus.Removed)
            && !await _seatGate.CanAdmitAsync(
                workspace.AccountId, invitation.WorkspaceId, userId, invitation.Role == WorkspaceRole.Guest, ct))
        {
            // An invited person learns that joining has to wait, not that the account owes money. The invitation stays Pending.
            var onHold = await _seatGate.ExplainRefusalAsync(workspace.AccountId, ct) == BillingSeatRefusal.PaymentOverdue;
            var message = onHold
                ? "This workspace is not taking new people right now. Your invitation stays valid until it expires: ask the person who invited you when to try again."
                : invitation.Role == WorkspaceRole.Guest
                ? "The guest limit of this account's plan has been reached. Ask an account owner to upgrade the plan."
                : "The member limit of this account's plan has been reached. Ask an account owner to upgrade the plan.";
            if (existingMember is not null)
                throw new Notrelix.Domain.Common.Exceptions.BusinessRuleException(
                    onHold
                        ? Notrelix.Domain.Workspaces.WorkspaceRuleCodes.Workspaces_Member_SeatsOnHold
                        : Notrelix.Domain.Workspaces.WorkspaceRuleCodes.Workspaces_Member_SeatUnavailable,
                    message);
            return Result<AcceptInvitationResultDto>.Failure(message);
        }

        if (invitation.InitialEntries.Count > 0
            && !await _initialEntries.AllTargetsEligibleAsync(invitation.WorkspaceId, invitation.InitialEntries, ct))
        {
            return Result<AcceptInvitationResultDto>.Failure(
                "A team or space named by this invitation is no longer available. Ask for a new invitation.");
        }

        // Every check that can refuse has passed and the token was valid, unexpired, pending and addressed to exactly this
        // user's address: the caller may treat the address as proven. Nothing before this point confirms anything, because
        // a Failure result is still committed by the data session.
        if (onAddressProven is not null)
            await onAddressProven(ct);

        if (invitation.ResourceGrant is { } grant)
        {
            // Governance creates the explicit entry for the guest's User identity,
            // capped at Editor (GOV-030); an existing entry is reused, never lowered.
            var outcome = await _guestResourceAccess.EnsureGuestEntryAsync(
                new GuestResourceEntryRequest(
                    workspace.AccountId,
                    invitation.WorkspaceId,
                    grant.ResourceKind,
                    grant.ResourceId,
                    userId,
                    grant.Level,
                    invitation.InvitedBy,
                    now),
                ct);

            if (outcome == GuestResourceEntryOutcome.ResourceUnavailable)
                return Result<AcceptInvitationResultDto>.Failure(
                    "The shared resource is no longer available.");

            await _auditService.RecordAsync(
                invitation.WorkspaceId,
                userId,
                "AcceptResourceInvitation",
                ResourceRef.Create(ResourceKind.Create(grant.ResourceKind), grant.ResourceId, invitation.WorkspaceId),
                AuditMetadata.Create(),
                AuditSeverity.Info,
                cancellationToken: ct);
        }

        if (existingMember is { Status: WorkspaceMemberStatus.Removed })
        {
            // The removed member returns with the invited role, like a direct add of a returning member.
            await _accountMembershipActions.EnsureAccountMembershipAsync(
                workspace.AccountId, userId, invitation.InvitedBy, now, ct);

            invitation.Accept(userId, now);
            await RecordAcceptedAsync(invitation, userId, ct);
            existingMember.Rejoin(invitation.Role, invitation.InvitedBy, now);

            await _grantProjection.SyncWorkspaceMemberGrantAsync(
                workspace.AccountId, invitation.WorkspaceId, userId, invitation.Role, now, ct);

            return Result<AcceptInvitationResultDto>.Success(ResultFor(workspace, invitation));
        }

        if (existingMember is not null)
        {
            // An invitation never changes the role of an existing Active membership (ChangeRole is the only path), and
            // its entries apply only where the CURRENT role may hold them: a Guest is not a Team member
            // (Workspaces_Team_GuestCannotJoin) and holds no Space entry, so none are applied and the audit trail names them.
            invitation.Accept(userId, now);
            await RecordAcceptedAsync(invitation, userId, ct);
            if (invitation.InitialEntries.Count > 0)
            {
                if (Notrelix.Domain.Workspaces.Rules.WorkspaceMemberRules.TakesGuestSeat(existingMember.Role))
                    await _auditService.RecordAsync(
                        invitation.WorkspaceId,
                        userId,
                        "AcceptInvitationEntriesSkipped",
                        ResourceRef.Create(ResourceKind.Create("workspaces.workspace"), invitation.WorkspaceId, invitation.WorkspaceId),
                        AuditMetadata.Create(),
                        AuditSeverity.Info,
                        cancellationToken: ct,
                        change: new AuditChange("workspaces.member", userId, null,
                            new { skippedEntries = invitation.InitialEntries.Select(e => new { kind = e.Kind.ToString(), e.TargetId, e.Role }) }));
                else
                    await _initialEntries.ApplyAsync(
                        invitation.WorkspaceId, userId, existingMember.Id, invitation.InvitedBy,
                        invitation.InitialEntries, now, ct);
            }

            return Result<AcceptInvitationResultDto>.Success(
                ResultFor(workspace, invitation));
        }

        await _accountMembershipActions
            .EnsureAccountMembershipAsync(
                workspace.AccountId,
                userId,
                invitation.InvitedBy,
                now,
                ct);

        invitation.Accept(userId, now);
        await RecordAcceptedAsync(invitation, userId, ct);

        var member = WorkspaceMember.Create(
            workspace.AccountId,
            invitation.WorkspaceId,
            userId,
            invitation.Role,
            invitation.InvitedBy,
            now);

        _workspaceContext.WorkspaceMembers.Add(member);

        await _grantProjection.SyncWorkspaceMemberGrantAsync(
            workspace.AccountId,
            invitation.WorkspaceId,
            userId,
            invitation.Role,
            now,
            ct);

        if (invitation.InitialEntries.Count > 0)
        {
            // A Guest is not a Team member (Workspaces_Team_GuestCannotJoin): an invitation already in flight that names a
            // Team for a Guest has that Team entry skipped, and the audit trail names it. Space entries still apply.
            var skipped = invitation.Role == WorkspaceRole.Guest
                ? invitation.InitialEntries.Where(e => e.Kind == WorkspaceInvitationEntryKind.Team).ToList()
                : [];
            if (skipped.Count > 0)
                await RecordSkippedEntriesAsync(invitation, userId, skipped, ct);

            var applicable = invitation.InitialEntries.Except(skipped).ToList();
            if (applicable.Count > 0)
                await _initialEntries.ApplyAsync(
                    invitation.WorkspaceId, userId, member.Id, invitation.InvitedBy, applicable, now, ct);
        }

        return Result<AcceptInvitationResultDto>.Success(
            ResultFor(workspace, invitation));
    }

    private Task RecordSkippedEntriesAsync(
        WorkspaceInvitation invitation, Guid userId, IReadOnlyList<WorkspaceInvitationInitialEntry> skipped, CancellationToken ct) =>
        _auditService.RecordAsync(
            invitation.WorkspaceId,
            userId,
            "AcceptInvitationEntriesSkipped",
            ResourceRef.Create(ResourceKind.Create("workspaces.workspace"), invitation.WorkspaceId, invitation.WorkspaceId),
            AuditMetadata.Create(),
            AuditSeverity.Info,
            cancellationToken: ct,
            change: new AuditChange("workspaces.member", userId, null,
                new { skippedEntries = skipped.Select(e => new { kind = e.Kind.ToString(), e.TargetId, e.Role }) }));

    // A resource invitation already writes its own accept row (AcceptResourceInvitation), so only a plain workspace
    // invitation, which admits its invitee as a member, writes this one. The row names the invitation, never the address.
    private Task RecordAcceptedAsync(WorkspaceInvitation invitation, Guid userId, CancellationToken ct)
    {
        if (invitation.IsResourceInvitation)
            return Task.CompletedTask;

        return WorkspaceChangeAudit.RecordAsync(
            _auditService, invitation.WorkspaceId, userId, WorkspaceChangeAudit.InvitationAccepted,
            WorkspaceChangeAudit.WorkspaceTarget(invitation.WorkspaceId), "Invitation", invitation.Id,
            new { status = WorkspaceInvitationStatus.Pending.ToString() }, new { status = invitation.Status.ToString() }, ct);
    }

    private static AcceptInvitationResultDto ResultFor(Workspace workspace, WorkspaceInvitation invitation) =>
        new(workspace.Slug, invitation.WorkspaceId, invitation.ResourceGrant?.ResourceKind, invitation.ResourceGrant?.ResourceId);

    private static string NormalizeEmail(string email)
        => email.Trim().ToLowerInvariant();
}
