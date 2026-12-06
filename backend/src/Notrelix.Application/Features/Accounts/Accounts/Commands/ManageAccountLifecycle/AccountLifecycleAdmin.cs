using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Accounts.Abstractions;
using Notrelix.Application.Features.Accounts.Audit;
using Notrelix.Application.Features.Accounts.Public.Status;
using Notrelix.Application.Features.Identity.Security.Abstractions;
using Notrelix.Application.Features.Identity.Security.DTOs;
using Notrelix.Application.Features.Workspaces.Public.Lifecycle;
using Notrelix.Domain.Accounts.Accounts;
using Notrelix.Domain.Accounts.Audit;
using Notrelix.Domain.Accounts.Invitations;
using Notrelix.Domain.Accounts.Members;

namespace Notrelix.Application.Features.Accounts.Admin;

public sealed record AccountCloseImpactDto(
    string Name, string Status, long Version, int Members, int PendingInvitations, int Workspaces, int Routes, int ReopenWindowDays, DateTimeOffset? ClosedAt);

/// <summary>What closing the Account would touch, and what the Owner reads on the closed screen. Owner only.</summary>
public sealed record GetAccountCloseImpactQuery
    : IQuery<Result<AccountCloseImpactDto>>, IAuthenticatedRequest, IAccountRequest, IReadRequest, IRequirePermission
{
    public PermissionAction Action => PermissionAction.ManageAccountLifecycle;
    public ResourceRef? Resource => null;
}

public sealed class GetAccountCloseImpactQueryHandler : IRequestHandler<GetAccountCloseImpactQuery, Result<AccountCloseImpactDto>>
{
    private readonly IAccountDbContext _context;
    private readonly IAccountWorkspaceFacts _workspaces;
    private readonly ICurrentRequestContext _request;

    public GetAccountCloseImpactQueryHandler(IAccountDbContext context, IAccountWorkspaceFacts workspaces, ICurrentRequestContext request)
    {
        _context = context;
        _workspaces = workspaces;
        _request = request;
    }

    public async Task<Result<AccountCloseImpactDto>> Handle(GetAccountCloseImpactQuery query, CancellationToken ct)
    {
        var accountId = _request.RequireAccountId();
        var account = await _context.Accounts.AsNoTracking().FirstOrDefaultAsync(a => a.Id == accountId && a.DeletedAt == null, ct)
            ?? throw new NotFoundException(nameof(Account), accountId);
        var members = await _context.AccountMembers.AsNoTracking()
            .CountAsync(m => m.AccountId == accountId && m.DeletedAt == null && m.Status == AccountMemberStatus.Active, ct);
        var invitations = await _context.AccountInvitations.AsNoTracking()
            .CountAsync(i => i.AccountId == accountId && i.Status == AccountInvitationStatus.Pending, ct);
        var routes = await _context.WorkspaceRoutes.AsNoTracking().CountAsync(r => r.AccountId == accountId && r.DeletedAt == null, ct);
        var workspaces = (await _workspaces.ListAsync(accountId, ct)).Count;
        return Result<AccountCloseImpactDto>.Success(new AccountCloseImpactDto(
            account.Name, account.Status.ToString(), account.Version, members, invitations, workspaces, routes,
            AccountClosurePolicy.ReopenWindowDays,
            account.Status == AccountStatus.Closed ? account.UpdatedAt : null));
    }
}

internal static class AccountLifecycleStepUp
{
    /// <summary>Spends the single-use proof; null when it holds, else the refusal to return.</summary>
    public static async Task<Result?> SpendAsync(
        ISecurityStepUpService stepUp, ICurrentRequestContext request, string? proof, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(proof) || request.SessionId is not { } sessionId)
            return Result.Failure(new ApplicationError(
                AccountAdminErrors.StepUpRequired, "Strong verification is required for this action.", ApplicationErrorType.PreconditionFailed));
        var spent = await stepUp.ConsumeAsync(proof, request.UserId, sessionId, StepUpPurpose.ManageAccountLifecycle, ct);
        return spent.Succeeded ? null : spent;
    }
}

/// <summary>
/// Owner closes the Account: read-only for everyone, nothing deleted, reversible for 30 days. Needs the Account name
/// typed back, the Account version and a fresh step-up proof. Already Closed is a no-op.
/// </summary>
public sealed record CloseAccountCommand(Guid AccountId, string ConfirmName, long ExpectedVersion, string StepUpToken)
    : ICommand<Result>, IWriteRequest, IAuthenticatedRequest, IAccountRequest, IRequirePermission, IExpectedVersionRequest
{
    public PermissionAction Action => PermissionAction.ManageAccountLifecycle;
    public ResourceRef? Resource => null;
    long IExpectedVersionRequest.ExpectedVersion => ExpectedVersion;
    ResourceRef IExpectedVersionRequest.Resource => ResourceRef.Create(ResourceKind.Create("accounts.account"), AccountId);
}

public sealed class CloseAccountCommandHandler : IRequestHandler<CloseAccountCommand, Result>
{
    private readonly IAccountDbContext _context;
    private readonly ISecurityStepUpService _stepUp;
    private readonly AccountAdminChangeLog _changes;
    private readonly ICurrentRequestContext _request;
    private readonly IDateTimeProvider _clock;

    public CloseAccountCommandHandler(
        IAccountDbContext context, ISecurityStepUpService stepUp, AccountAdminChangeLog changes, ICurrentRequestContext request, IDateTimeProvider clock)
    {
        _context = context;
        _stepUp = stepUp;
        _changes = changes;
        _request = request;
        _clock = clock;
    }

    public async Task<Result> Handle(CloseAccountCommand request, CancellationToken ct)
    {
        var accountId = _request.RequireAccountId();
        var account = await _context.Accounts.FirstOrDefaultAsync(a => a.Id == accountId && a.DeletedAt == null, ct)
            ?? throw new NotFoundException(nameof(Account), accountId);
        if (account.Status == AccountStatus.Closed) return Result.Success();

        if (!string.Equals(request.ConfirmName?.Trim(), account.Name, StringComparison.Ordinal))
            return Result.Failure(new ApplicationError(
                AccountAdminErrors.NameMismatch, "Type the account name exactly to confirm.", ApplicationErrorType.Validation, "confirmName"));

        var refused = await AccountLifecycleStepUp.SpendAsync(_stepUp, _request, request.StepUpToken, ct);
        if (refused is not null) return refused;

        account.Archive(_request.UserId, _clock.UtcNow);
        _changes.Record(accountId, AccountAdminChangeKinds.AccountClosed, "Account closed (read-only, data kept)");
        return Result.Success();
    }
}

/// <summary>
/// Owner reopens a Closed Account inside its reopen window. The only write the access policy lets through on a Closed
/// Account (<see cref="IAccountReopenRequest"/>); the handler re-checks the window and writes the audit row with the actor
/// and the reason. Already Active is a no-op.
/// </summary>
public sealed record ReopenAccountCommand(Guid AccountId, long ExpectedVersion, string StepUpToken, string? Reason)
    : ICommand<Result>, IWriteRequest, IAuthenticatedRequest, IAccountRequest, IRequirePermission, IExpectedVersionRequest, IAccountReopenRequest
{
    public PermissionAction Action => PermissionAction.ManageAccountLifecycle;
    public ResourceRef? Resource => null;
    long IExpectedVersionRequest.ExpectedVersion => ExpectedVersion;
    ResourceRef IExpectedVersionRequest.Resource => ResourceRef.Create(ResourceKind.Create("accounts.account"), AccountId);
}

public sealed class ReopenAccountCommandHandler : IRequestHandler<ReopenAccountCommand, Result>
{
    private readonly IAccountDbContext _context;
    private readonly ISecurityStepUpService _stepUp;
    private readonly AccountAdminChangeLog _changes;
    private readonly ICurrentRequestContext _request;
    private readonly IDateTimeProvider _clock;

    public ReopenAccountCommandHandler(
        IAccountDbContext context, ISecurityStepUpService stepUp, AccountAdminChangeLog changes, ICurrentRequestContext request, IDateTimeProvider clock)
    {
        _context = context;
        _stepUp = stepUp;
        _changes = changes;
        _request = request;
        _clock = clock;
    }

    public async Task<Result> Handle(ReopenAccountCommand request, CancellationToken ct)
    {
        var accountId = _request.RequireAccountId();
        var account = await _context.Accounts.FirstOrDefaultAsync(a => a.Id == accountId && a.DeletedAt == null, ct)
            ?? throw new NotFoundException(nameof(Account), accountId);
        if (account.Status != AccountStatus.Closed) return Result.Success();

        var now = _clock.UtcNow;
        if (account.UpdatedAt is not { } closedAt || now - closedAt > TimeSpan.FromDays(AccountClosurePolicy.ReopenWindowDays))
            throw new ForbiddenException("This account was closed too long ago to be reopened.");

        var refused = await AccountLifecycleStepUp.SpendAsync(_stepUp, _request, request.StepUpToken, ct);
        if (refused is not null) return refused;

        account.Reopen(_request.UserId, now);
        var reason = string.IsNullOrWhiteSpace(request.Reason) ? "no reason given" : request.Reason.Trim();
        _changes.Record(accountId, AccountAdminChangeKinds.AccountReopened,
            $"Account reopened by its Owner, closed {(int)(now - closedAt).TotalDays} days ago: {reason}");
        return Result.Success();
    }
}
