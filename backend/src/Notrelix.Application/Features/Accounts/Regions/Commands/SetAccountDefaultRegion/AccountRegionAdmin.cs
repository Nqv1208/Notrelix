using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Accounts.Abstractions;
using Notrelix.Application.Features.Accounts.Audit;
using Notrelix.Domain.Accounts.Accounts;
using Notrelix.Domain.Accounts.Audit;

namespace Notrelix.Application.Features.Accounts.Admin;

/// <summary>The data regions an Account may choose as its default (the supported list; never silently replaced).</summary>
public static class AccountDataRegions
{
    public static readonly IReadOnlyList<AccountRegionOptionDto> Supported =
    [
        new("eu", "Europe"),
        new("us", "United States"),
        new("ap", "Asia Pacific"),
    ];

    public static bool IsSupported(string? code) => Supported.Any(r => string.Equals(r.Code, code, StringComparison.Ordinal));
}

public sealed record AccountRegionOptionDto(string Code, string Name);

public sealed record AccountRegionDto(string? DefaultRegionCode, long Version, IReadOnlyList<AccountRegionOptionDto> Supported);

public sealed record GetAccountRegionQuery
    : IQuery<Result<AccountRegionDto>>, IAuthenticatedRequest, IAccountRequest, IReadRequest, IRequirePermission
{
    public PermissionAction Action => PermissionAction.ManageAccount;
    public ResourceRef? Resource => null;
}

public sealed class GetAccountRegionQueryHandler : IRequestHandler<GetAccountRegionQuery, Result<AccountRegionDto>>
{
    private readonly IAccountDbContext _context;
    private readonly ICurrentRequestContext _request;

    public GetAccountRegionQueryHandler(IAccountDbContext context, ICurrentRequestContext request)
    {
        _context = context;
        _request = request;
    }

    public async Task<Result<AccountRegionDto>> Handle(GetAccountRegionQuery query, CancellationToken ct)
    {
        var accountId = _request.RequireAccountId();
        var account = await _context.Accounts.AsNoTracking().FirstOrDefaultAsync(a => a.Id == accountId && a.DeletedAt == null, ct)
            ?? throw new NotFoundException(nameof(Account), accountId);
        return Result<AccountRegionDto>.Success(new AccountRegionDto(account.DefaultRegionCode, account.Version, AccountDataRegions.Supported));
    }
}

/// <summary>Sets the region new data defaults to. Existing data does not move. An unsupported code changes nothing.</summary>
public sealed record SetAccountDefaultRegionCommand(Guid AccountId, string RegionCode, long ExpectedVersion)
    : ICommand<Result>, IWriteRequest, IAuthenticatedRequest, IAccountRequest, IRequirePermission, IExpectedVersionRequest
{
    public PermissionAction Action => PermissionAction.ManageAccount;
    public ResourceRef? Resource => null;
    long IExpectedVersionRequest.ExpectedVersion => ExpectedVersion;
    ResourceRef IExpectedVersionRequest.Resource => ResourceRef.Create(ResourceKind.Create("accounts.account"), AccountId);
}

public sealed class SetAccountDefaultRegionCommandHandler : IRequestHandler<SetAccountDefaultRegionCommand, Result>
{
    private readonly IAccountDbContext _context;
    private readonly AccountAdminChangeLog _changes;
    private readonly ICurrentRequestContext _request;
    private readonly IDateTimeProvider _clock;

    public SetAccountDefaultRegionCommandHandler(
        IAccountDbContext context, AccountAdminChangeLog changes, ICurrentRequestContext request, IDateTimeProvider clock)
    {
        _context = context;
        _changes = changes;
        _request = request;
        _clock = clock;
    }

    public async Task<Result> Handle(SetAccountDefaultRegionCommand request, CancellationToken ct)
    {
        var accountId = _request.RequireAccountId();
        // Loaded first: the expected-version guard binds to the tracked Account even when the refusal changes nothing.
        var account = await _context.Accounts.FirstOrDefaultAsync(a => a.Id == accountId && a.DeletedAt == null, ct)
            ?? throw new NotFoundException(nameof(Account), accountId);
        if (!AccountDataRegions.IsSupported(request.RegionCode))
            return Result.Failure(new ApplicationError(
                AccountAdminErrors.RegionUnsupported, "This region is not supported.", ApplicationErrorType.Validation, "regionCode"));

        var before = account.DefaultRegionCode;
        account.UpdateDefaultRegion(request.RegionCode, _request.UserId, _clock.UtcNow);
        if (account.DefaultRegionCode != before)
            _changes.Record(accountId, AccountAdminChangeKinds.DefaultRegionChanged, $"Default region {before ?? "none"} → {account.DefaultRegionCode}");
        return Result.Success();
    }
}
