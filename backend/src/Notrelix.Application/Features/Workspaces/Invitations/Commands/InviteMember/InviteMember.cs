using global::Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Workspaces.Audit;
using Notrelix.Application.Common.Tokens;
using Notrelix.Application.Events.Workspaces;
using Notrelix.Application.Features.Governance.Public.Visibility;
using Notrelix.Application.Features.Workspaces.Abstractions;
using Notrelix.Application.Features.Workspaces.Invitations.Services;
using Notrelix.Application.Features.Workspaces.Public.Invitations;
using Notrelix.Application.Features.Workspaces.Public.Members;
using Notrelix.Domain.Workspaces.Rules;

namespace Notrelix.Application.Features.Workspaces.Invitations.Commands.InviteMember;

/// <summary>
/// Workspace invitation (WSP-026): role Member or Guest, optional initial Team/Space
/// entries. Admin is no longer invitable; the Domain rejects it with
/// <c>Workspaces_Invitation_CannotInviteAsAdmin</c>, while an Admin invitation issued
/// before that rule stays acceptable. Naming entries is authorized by the pipeline:
/// ManageTeams for Team entries, ManageSpaces for Space entries, and both when the
/// invitation names both kinds (<see cref="IRequireAdditionalPermission"/>), because
/// Team composition and Space members are managed by Workspace Owner/Admin
/// (GOV-028); there is no handler role check. A person who is already an Active
/// member of the Workspace is refused with a coded conflict (409) and nothing is created or sent;
/// someone who was removed or suspended may be invited again.
/// </summary>
[IdempotencyOperation("workspaces.invitation.invite-member.v1")]
public record InviteMemberCommand(
    Guid WorkspaceId,
    string Email,
    WorkspaceRole Role,
    IReadOnlyList<InvitationInitialEntryInput>? InitialEntries = null
) : ICommand<Result<Guid>>, IWriteRequest, IAuthenticatedRequest, IWorkspaceRequest, IRequirePermission, IRequireAdditionalPermission, IRequireVerifiedEmail, IIdempotentRequest, IGuestInvitationRequest
{
    bool IGuestInvitationRequest.IntroducesGuest => Role.IntroducesGuest();

    private bool NamesKind(WorkspaceInvitationEntryKind kind) =>
        InitialEntries?.Any(e => string.Equals(e.Kind, kind.ToString(), StringComparison.OrdinalIgnoreCase)) == true;

    PermissionAction IRequirePermission.Action =>
        InitialEntries is not { Count: > 0 }
            ? PermissionAction.InviteMember
            : NamesKind(WorkspaceInvitationEntryKind.Team)
                ? PermissionAction.ManageTeams
                : PermissionAction.ManageSpaces;

    IReadOnlyList<string> IRequireAdditionalPermission.AdditionalActionNames =>
        NamesKind(WorkspaceInvitationEntryKind.Team) && NamesKind(WorkspaceInvitationEntryKind.Space)
            ? [nameof(PermissionAction.ManageSpaces)]
            : [];

    ResourceRef IRequirePermission.Resource => ResourceRef.Create(ResourceKind.Create("workspaces.workspace"), WorkspaceId, WorkspaceId);
}

public class InviteMemberCommandHandler : IRequestHandler<InviteMemberCommand, Result<Guid>>
{
    /// <summary>The stable public code of the refusal when a pending invitation already exists for the address.</summary>
    public const string PendingInvitationExistsErrorCode = "workspaces.invitation.pending-exists";

    private readonly IWorkspaceDbContext _workspaceContext;
    private readonly IActorLookupService _actorLookup;
    private readonly ICurrentRequestContext _requestContext;
    private readonly IDateTimeProvider _dateTimeProvider;
    private readonly IOneTimeTokenService _oneTimeTokenService;
    private readonly ISecretEncryptor _secretEncryptor;
    private readonly IIntegrationEventCollector _integrationEventCollector;
    private readonly InvitationInitialEntries _initialEntries;
    private readonly IMemberEmailDisclosure _memberEmails;
    private readonly IInvitationRateLimiter _rateLimiter;
    private readonly IResourceVisibility _visibility;
    private readonly IAuditService _audit;

    public InviteMemberCommandHandler(
        IWorkspaceDbContext workspaceContext,
        IActorLookupService actorLookup,
        ICurrentRequestContext requestContext,
        IDateTimeProvider dateTimeProvider,
        IOneTimeTokenService oneTimeTokenService,
        ISecretEncryptor secretEncryptor,
        IIntegrationEventCollector integrationEventCollector,
        InvitationInitialEntries initialEntries,
        IMemberEmailDisclosure memberEmails,
        IInvitationRateLimiter rateLimiter,
        IResourceVisibility visibility,
        IAuditService audit)
    {
        _audit = audit;
        _visibility = visibility;
        _rateLimiter = rateLimiter;
        _memberEmails = memberEmails;
        _initialEntries = initialEntries;
        _workspaceContext = workspaceContext;
        _actorLookup = actorLookup;
        _requestContext = requestContext;
        _dateTimeProvider = dateTimeProvider;
        _oneTimeTokenService = oneTimeTokenService;
        _secretEncryptor = secretEncryptor;
        _integrationEventCollector = integrationEventCollector;
    }

    public async Task<Result<Guid>> Handle(InviteMemberCommand request, CancellationToken ct)
    {
        await _rateLimiter.RequireAsync(request.WorkspaceId, _requestContext.UserId, ct);

        var workspace = await _workspaceContext.Workspaces
            .AsNoTracking()
            .FirstOrDefaultAsync(w => w.Id == request.WorkspaceId && w.Status == WorkspaceStatus.Active && w.DeletedAt == null, ct);

        if (workspace is null)
            throw new NotFoundException(nameof(Workspace), request.WorkspaceId);

        var cleanEmail = request.Email.Trim().ToLowerInvariant();
        var now = _dateTimeProvider.UtcNow;

        var entries = ToDomainEntries(request.InitialEntries);
        if (entries.Count > 0)
        {
            // Every refused entry is named (additive `entries` extension of the problem), so the form can show each one.
            // A Space the inviter cannot see is refused like a missing one (GOV-029), whatever their actions allow.
            var visibleSpaces = entries.Any(e => e.Kind == WorkspaceInvitationEntryKind.Space)
                ? (await _visibility.VisibleSpaceIdsAsync(request.WorkspaceId, _requestContext.UserId, ct)).ToHashSet()
                : new HashSet<Guid>();
            var refused = await _initialEntries.IneligibleEntriesAsync(request.WorkspaceId, entries, visibleSpaces, ct);
            if (refused.Count > 0)
                throw new Notrelix.Domain.Common.Exceptions.BusinessRuleException(
                    Notrelix.Domain.Workspaces.WorkspaceRuleCodes.Workspaces_Invitation_EntryTargetNotActive,
                    "Every initial team or space must be an active team or space of this workspace.",
                    new Dictionary<string, object?> { ["entries"] = refused });
        }

        if (await IsActiveMemberAsync(request.WorkspaceId, cleanEmail, ct))
            throw new ConflictException("This person is already a member of this workspace.", AlreadyMemberErrorCode);

        var hasActiveInvitation = await _workspaceContext.WorkspaceInvitations
            .AnyAsync(i => i.WorkspaceId == request.WorkspaceId
                           && i.Email == cleanEmail
                           && i.Status == WorkspaceInvitationStatus.Pending
                           && i.ResourceGrant == null
                           && i.ExpiresAt > now, ct);

        if (hasActiveInvitation)
            throw new ConflictException(
                "A pending invitation already exists for this email address.", PendingInvitationExistsErrorCode);

        var issuedToken = _oneTimeTokenService.Generate(TokenPurpose.WorkspaceInvitation);
        var invitationTokenHash = InvitationTokenHash.Create(issuedToken.TokenHash);

        var invitation = WorkspaceInvitation.Create(
            workspace.AccountId,
            request.WorkspaceId,
            cleanEmail,
            request.Role,
            invitationTokenHash,
            issuedToken.HashVersion,
            _requestContext.UserId,
            now,
            // The workspace setting decides how long an invitation waits.
            expiry: TimeSpan.FromDays(workspace.Settings.InvitationExpiryDays),
            initialEntries: entries);

        _workspaceContext.WorkspaceInvitations.Add(invitation);

        // The row names the invitation and its role, never the address: an invitee's email is not written to the audit log.
        await WorkspaceChangeAudit.RecordAsync(
            _audit, request.WorkspaceId, _requestContext.UserId, WorkspaceChangeAudit.InvitationCreated,
            WorkspaceChangeAudit.WorkspaceTarget(request.WorkspaceId), "Invitation", invitation.Id,
            null, new { role = invitation.Role.ToString() }, ct);

        var protectedToken = _secretEncryptor.Protect(
            issuedToken.RawToken,
            OneTimeTokenProtectionPurposes.WorkspaceInvitation);

        _integrationEventCollector.Add(
            new WorkspaceInvitationDeliveryRequestedIntegrationEventV1(
                EventId: Guid.CreateVersion7(),
                InvitationId: invitation.Id,
                AccountId: workspace.AccountId,
                WorkspaceId: workspace.Id,
                RecipientEmail: cleanEmail,
                ProtectedToken: protectedToken,
                HashVersion: issuedToken.HashVersion,
                TokenGeneration: invitation.TokenGeneration,
                ExpiresAt: invitation.ExpiresAt,
                InvitedBy: _requestContext.UserId,
                CorrelationId: Guid.CreateVersion7(),
                ActorUserId: _requestContext.UserId,
                OccurredAt: now));

        return Result<Guid>.Success(invitation.Id);
    }

    // shortcut: reads every active colleague's address through the disclosure rule (the inviter is an
    // Owner or Admin, who may see them), so the cost grows with the workspace; upgrade to a lookup by
    // address when workspaces reach tens of thousands of members. An Active Guest is not disclosed and
    // so is not refused here.
    private async Task<bool> IsActiveMemberAsync(Guid workspaceId, string email, CancellationToken ct)
    {
        var activeIds = await _workspaceContext.WorkspaceMembers
            .AsNoTracking()
            .Where(m => m.WorkspaceId == workspaceId)
            .Where(WorkspaceMemberRules.ActiveColleague)
            .Select(m => m.UserId)
            .ToListAsync(ct);

        var emails = await _memberEmails.ResolveAsync(workspaceId, activeIds, ct);
        return emails.Values.Any(e => string.Equals(e, email, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>The stable public code of the refusal when the person is already an Active member.</summary>
    public const string AlreadyMemberErrorCode = "workspaces.invitation.already-member";

    private static IReadOnlyList<WorkspaceInvitationInitialEntry> ToDomainEntries(
        IReadOnlyList<InvitationInitialEntryInput>? inputs)
    {
        if (inputs is null || inputs.Count == 0) return [];

        return inputs.Select(i => WorkspaceInvitationInitialEntry.Parse(i.Kind, i.TargetId, i.Role)).ToArray();
    }
}
