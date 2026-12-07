using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Accounts.Abstractions;
using Notrelix.Application.Features.Accounts.Audit;
using Notrelix.Application.Features.Accounts.Public.Domains;
using Notrelix.Domain.Accounts.Audit;
using Notrelix.Domain.Accounts.Domains;

namespace Notrelix.Application.Features.Accounts.Admin;

/// <summary>Owner switches auto-join on a Verified domain on or off. Off by default; enabling an unverified domain is refused.</summary>
public sealed record SetAccountDomainAutoJoinCommand(Guid DomainId, bool Enabled, long ExpectedVersion)
    : ICommand<Result>, IWriteRequest, IAuthenticatedRequest, IAccountRequest, IRequirePermission
{
    public PermissionAction Action => PermissionAction.ManageAccountSecurity;
    public ResourceRef? Resource => null;
}

public sealed class SetAccountDomainAutoJoinCommandHandler : IRequestHandler<SetAccountDomainAutoJoinCommand, Result>
{
    private readonly IAccountDbContext _context;
    private readonly AccountAdminChangeLog _changes;
    private readonly ICurrentRequestContext _request;
    private readonly IDateTimeProvider _clock;

    public SetAccountDomainAutoJoinCommandHandler(
        IAccountDbContext context, AccountAdminChangeLog changes, ICurrentRequestContext request, IDateTimeProvider clock)
    {
        _context = context;
        _changes = changes;
        _request = request;
        _clock = clock;
    }

    public async Task<Result> Handle(SetAccountDomainAutoJoinCommand request, CancellationToken ct)
    {
        var accountId = _request.RequireAccountId();
        var domain = await _context.AccountDomains.FirstOrDefaultAsync(d => d.Id == request.DomainId && d.AccountId == accountId, ct)
            ?? throw new NotFoundException(nameof(AccountDomain), request.DomainId);
        AccountAdminSupport.RequireVersion(domain.Version, request.ExpectedVersion);

        var before = domain.Version;
        if (request.Enabled) domain.EnableAutoJoin(_request.UserId, _clock.UtcNow);
        else domain.DisableAutoJoin(_request.UserId, _clock.UtcNow);
        if (domain.Version != before)
            _changes.Record(accountId, AccountAdminChangeKinds.DomainAutoJoinChanged,
                $"Auto-join for {domain.Domain} {AccountAdminChangeLog.OnOff(request.Enabled)}");
        return Result.Success();
    }
}

/// <summary>
/// The sign-in completion hook: after a sign-in succeeded, adds the person as a Member (never to a Workspace) of the
/// Accounts that auto-join the Verified domain of their confirmed email. It never blocks or fails the sign-in: an
/// error is logged and the sign-in continues.
/// </summary>
public sealed class AccountDomainAutoJoin : IAccountDomainAutoJoin
{
    private readonly IAccountAdminStore _store;
    private readonly ILogger<AccountDomainAutoJoin> _logger;

    public AccountDomainAutoJoin(IAccountAdminStore store, ILogger<AccountDomainAutoJoin> logger)
    {
        _store = store;
        _logger = logger;
    }

    public async Task TryJoinAsync(Guid userId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        try
        {
            var joined = await _store.JoinByVerifiedDomainAsync(userId, now, cancellationToken);
            if (joined > 0) _logger.LogInformation("Domain auto-join added a person to {Count} account(s)", joined);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Domain auto-join failed; the sign-in continues");
        }
    }
}
