using Notrelix.Domain.Accounts.Audit;
using Notrelix.Application.Features.Accounts.Audit;
using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Accounts.Abstractions;
using Notrelix.Application.Features.Accounts.Abstractions.Records;
using Notrelix.Application.Features.Accounts.Security;
using Notrelix.Application.Features.Billing.Public.Facts;
using Notrelix.Domain.Accounts.Domains;
using Notrelix.Domain.Accounts.IdentityProviders;

namespace Notrelix.Application.Features.Accounts.Sso.Commands.SetSsoRequired;

/// <summary>
/// Turns the single sign-on requirement on or off (Owner only). It can be turned on only while the Account has an Active
/// provider and at least one Verified domain.
/// </summary>
public sealed record SetSsoRequiredCommand(bool Required)
    : ICommand<Result>, IWriteRequest, IAuthenticatedRequest, IAccountRequest, IRequirePermission
{
    public PermissionAction Action => PermissionAction.ManageAccountSecurity;
    public ResourceRef? Resource => null;
}

public sealed class SetSsoRequiredCommandHandler : IRequestHandler<SetSsoRequiredCommand, Result>
{
    private readonly IAccountDbContext _context;
    private readonly AccountAdminChangeLog _changes;
    private readonly ICurrentRequestContext _currentUser;
    private readonly IDateTimeProvider _clock;
    private readonly IBillingCapabilityFacts _billing;

    public SetSsoRequiredCommandHandler(IAccountDbContext context, ICurrentRequestContext currentUser, IDateTimeProvider clock, AccountAdminChangeLog changes,
        IBillingCapabilityFacts billing)
    {
        _billing = billing;
        _context = context;
        _changes = changes;
        _currentUser = currentUser;
        _clock = clock;
    }

    public async Task<Result> Handle(SetSsoRequiredCommand request, CancellationToken cancellationToken)
    {
        var accountId = _currentUser.RequireAccountId();
        var userId = _currentUser.UserId;
        var now = _clock.UtcNow;

        var setting = await _context.AccountSettingsEntities.FirstOrDefaultAsync(
            s => s.AccountId == accountId && s.SettingKey == AccountSecuritySettingKeys.RequireSso, cancellationToken);
        var before = setting?.SettingValue ?? AccountSecuritySettingKeys.False;

        // Only turning it on asks the plan: turning it off, and repeating what is already on, never do.
        if (request.Required && before != AccountSecuritySettingKeys.True)
            await AccountSsoPlan.EnsureIncludedAsync(_billing, accountId, cancellationToken);

        if (request.Required
            && (!await _context.AccountIdentityProviders.AnyAsync(
                    p => p.AccountId == accountId && p.Status == AccountIdentityProvider.StatusActive, cancellationToken)
                || !await _context.AccountDomains.AnyAsync(
                    d => d.AccountId == accountId && d.VerificationStatus == DomainVerificationStatus.Verified, cancellationToken)))
            throw new ConflictException(
                "Single sign-on needs an active provider and at least one verified domain.", AccountSsoErrorCodes.NotReady);

        var value = request.Required ? AccountSecuritySettingKeys.True : AccountSecuritySettingKeys.False;
        if (before != value)
            _changes.Record(accountId, AccountAdminChangeKinds.SsoRequirementChanged, AccountAdminChangeLog.OnOff(request.Required));

        if (setting is null)
        {
            _context.AccountSettingsEntities.Add(new AccountSettingRecord
            {
                Id = Guid.CreateVersion7(),
                AccountId = accountId,
                SettingKey = AccountSecuritySettingKeys.RequireSso,
                SettingValue = value,
                CreatedAt = now,
                CreatedBy = userId
            });
        }
        else if (setting.SettingValue != value)
        {
            setting.SettingValue = value;
            setting.UpdatedAt = now;
            setting.UpdatedBy = userId;
        }

        return Result.Success();
    }
}
