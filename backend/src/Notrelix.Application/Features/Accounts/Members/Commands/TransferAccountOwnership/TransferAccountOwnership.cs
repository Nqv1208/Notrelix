using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Accounts.Abstractions;
using Notrelix.Application.Features.Accounts.Audit;
using Notrelix.Application.Features.Identity.Security.Abstractions;
using Notrelix.Domain.Accounts.Audit;
using Notrelix.Domain.Accounts.Members;

namespace Notrelix.Application.Features.Accounts.Admin;

/// <summary>
/// The Owner makes another active member an Owner and, unless they keep the role, becomes an Admin. The new Owner is
/// promoted first and the caller steps down second, in one transaction under the owner lock, so the Account holds an
/// Owner at every moment. Needs the member's version and a fresh step-up proof. A target that is already an Owner is a no-op.
/// </summary>
public sealed record TransferAccountOwnershipCommand(Guid MemberId, bool KeepOwnerRole, long ExpectedVersion, string StepUpToken)
    : ICommand<Result>, IWriteRequest, IAuthenticatedRequest, IAccountRequest, IRequirePermission
{
    public PermissionAction Action => PermissionAction.ManageAccountLifecycle;
    public ResourceRef? Resource => null;
}

public sealed class TransferAccountOwnershipCommandHandler : IRequestHandler<TransferAccountOwnershipCommand, Result>
{
    private readonly IAccountDbContext _context;
    private readonly IAccountAdminStore _store;
    private readonly ISecurityStepUpService _stepUp;
    private readonly AccountAdminChangeLog _changes;
    private readonly ICurrentRequestContext _request;
    private readonly IDateTimeProvider _clock;

    public TransferAccountOwnershipCommandHandler(
        IAccountDbContext context, IAccountAdminStore store, ISecurityStepUpService stepUp, AccountAdminChangeLog changes,
        ICurrentRequestContext request, IDateTimeProvider clock)
    {
        _context = context;
        _store = store;
        _stepUp = stepUp;
        _changes = changes;
        _request = request;
        _clock = clock;
    }

    public async Task<Result> Handle(TransferAccountOwnershipCommand request, CancellationToken ct)
    {
        var accountId = _request.RequireAccountId();
        await _store.LockOwnersAsync(accountId, ct);

        var members = await _context.AccountMembers
            .Where(m => m.AccountId == accountId && m.DeletedAt == null).ToListAsync(ct);
        var actor = members.FirstOrDefault(m => m.UserId == _request.UserId && m.Status == AccountMemberStatus.Active)
            ?? throw new NotFoundException("Member", _request.UserId);
        var target = members.FirstOrDefault(m => m.Id == request.MemberId)
            ?? throw new NotFoundException("Member", request.MemberId);

        AccountAdminSupport.RequireRoleAuthority(actor.Role, AccountRole.Owner);
        if (target.UserId == actor.UserId)
            return Result.Failure(new ApplicationError(
                AccountAdminErrors.TransferToSelf, "Choose another member to hand the Account to.", ApplicationErrorType.Validation, "memberId"));
        if (target.Role == AccountRole.Owner && target.Status == AccountMemberStatus.Active) return Result.Success();
        if (target.Status != AccountMemberStatus.Active)
            return Result.Failure(new ApplicationError(
                AccountAdminErrors.TransferTargetInactive, "Only an active member can become the Owner.", ApplicationErrorType.Validation, "memberId"));
        AccountAdminSupport.RequireVersion(target.Version, request.ExpectedVersion);

        var refused = await AccountLifecycleStepUp.SpendAsync(_stepUp, _request, request.StepUpToken, ct);
        if (refused is not null) return refused;

        var now = _clock.UtcNow;
        var owners = members.Count(m => m.Role == AccountRole.Owner && m.Status == AccountMemberStatus.Active);
        target.ChangeRole(AccountRole.Owner, _request.UserId, owners, now);
        await _store.SetMemberGrantAsync(accountId, target.UserId, AccountRole.Owner, "Active", now, ct);

        var detail = $"Ownership of the Account given to member {target.UserId}";
        if (!request.KeepOwnerRole)
        {
            actor.StepDownFromOwner(AccountRole.Admin, owners + 1, now);
            await _store.StepDownOwnerGrantAsync(accountId, actor.UserId, AccountRole.Admin, now, ct);
            detail += "; the previous Owner is now an Admin";
        }
        _changes.Record(accountId, AccountAdminChangeKinds.OwnershipTransferred, detail);
        return Result.Success();
    }
}
