using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Accounts.Abstractions;
using Notrelix.Application.Features.Accounts.Audit;
using Notrelix.Domain.Accounts.Accounts;
using Notrelix.Domain.Accounts.Audit;

namespace Notrelix.Application.Features.Accounts.Accounts.Commands.SetAccountLegalName;

/// <summary>Sets or clears the Account's legal name (blank clears). Owner and Admin, with the version the screen read.</summary>
public record SetAccountLegalNameCommand(Guid AccountId, string? LegalName, long ExpectedVersion)
    : ICommand<Result>, IWriteRequest, IAuthenticatedRequest, IAccountRequest, IRequirePermission, IExpectedVersionRequest
{
    public PermissionAction Action => PermissionAction.ManageAccount;
    public ResourceRef? Resource => null;
    long IExpectedVersionRequest.ExpectedVersion => ExpectedVersion;
    ResourceRef IExpectedVersionRequest.Resource => ResourceRef.Create(ResourceKind.Create("accounts.account"), AccountId);
}

public class SetAccountLegalNameCommandValidator : AbstractValidator<SetAccountLegalNameCommand>
{
    public SetAccountLegalNameCommandValidator()
    {
        RuleFor(x => x.LegalName).MaximumLength(200);
        RuleFor(x => x.ExpectedVersion).MustBeAnAuthoritativeVersion();
    }
}

public class SetAccountLegalNameCommandHandler : IRequestHandler<SetAccountLegalNameCommand, Result>
{
    private readonly IAccountDbContext _context;
    private readonly AccountAdminChangeLog _changes;
    private readonly ICurrentRequestContext _currentUser;
    private readonly IDateTimeProvider _dateTimeProvider;

    public SetAccountLegalNameCommandHandler(
        IAccountDbContext context,
        ICurrentRequestContext currentUser,
        IDateTimeProvider dateTimeProvider,
        AccountAdminChangeLog changes)
    {
        _context = context;
        _changes = changes;
        _currentUser = currentUser;
        _dateTimeProvider = dateTimeProvider;
    }

    public async Task<Result> Handle(SetAccountLegalNameCommand request, CancellationToken cancellationToken)
    {
        var accountId = _currentUser.RequireAccountId();

        var account = await _context.Accounts.FirstOrDefaultAsync(a => a.Id == accountId, cancellationToken)
            ?? throw new NotFoundException(nameof(Account), accountId);

        var before = account.LegalName;
        account.SetLegalName(request.LegalName, _currentUser.UserId, _dateTimeProvider.UtcNow);
        if (account.LegalName != before)
            _changes.Record(accountId, AccountAdminChangeKinds.AccountLegalNameChanged, $"{before ?? "(none)"} → {account.LegalName ?? "(none)"}");
        return Result.Success();
    }
}
