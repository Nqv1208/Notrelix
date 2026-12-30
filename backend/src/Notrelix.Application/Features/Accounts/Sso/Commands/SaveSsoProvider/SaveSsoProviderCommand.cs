using Notrelix.Domain.Accounts.Audit;
using Notrelix.Application.Features.Accounts.Audit;
using Notrelix.Application.Common.Models;
using Notrelix.Application.Common.Oidc;
using Notrelix.Application.Features.Accounts.Abstractions;
using Notrelix.Application.Features.Accounts.Security;
using Notrelix.Application.Features.Billing.Public.Facts;
using Notrelix.Domain.Accounts.IdentityProviders;

namespace Notrelix.Application.Features.Accounts.Sso.Commands.SaveSsoProvider;

/// <summary>
/// Saves the Account's OIDC provider (one per Account; a second save replaces the configuration) and validates it by
/// reading its discovery document. The client secret is optional on update (the stored one is kept) and is never returned.
/// Replacing an existing provider quotes its version (<paramref name="ExpectedVersion"/>); a stale or missing version changes nothing.
/// </summary>
public sealed record SaveSsoProviderCommand(string Name, string IssuerUrl, string ClientId, string? ClientSecret, bool JitProvisioning, long? ExpectedVersion = null)
    : ICommand<Result<SsoProviderSaveDto>>, IWriteRequest, IAuthenticatedRequest, IAccountRequest, IRequirePermission
{
    public PermissionAction Action => PermissionAction.ManageAccountSecurity;
    public ResourceRef? Resource => null;

    // The secret never reaches a log line through the request's own ToString.
    public override string ToString() => $"SaveSsoProviderCommand {{ Name = {Name}, IssuerUrl = {IssuerUrl}, ClientId = {ClientId} }}";
}

public sealed class SaveSsoProviderCommandValidator : AbstractValidator<SaveSsoProviderCommand>
{
    public SaveSsoProviderCommandValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(AccountSsoSupport.MaxNameLength);
        RuleFor(x => x.IssuerUrl).NotEmpty().MaximumLength(AccountSsoSupport.MaxIssuerLength);
        RuleFor(x => x.ClientId).NotEmpty().MaximumLength(AccountSsoSupport.MaxClientIdLength);
        RuleFor(x => x.ClientSecret).MaximumLength(AccountSsoSupport.MaxClientSecretLength);
    }
}

public sealed class SaveSsoProviderCommandHandler : IRequestHandler<SaveSsoProviderCommand, Result<SsoProviderSaveDto>>
{
    private readonly IAccountDbContext _context;
    private readonly AccountAdminChangeLog _changes;
    private readonly ICurrentRequestContext _currentUser;
    private readonly IDateTimeProvider _clock;
    private readonly ISecretEncryptor _encryptor;
    private readonly IOidcDiscoveryClient _discovery;
    private readonly IBillingCapabilityFacts _billing;

    public SaveSsoProviderCommandHandler(
        IAccountDbContext context,
        ICurrentRequestContext currentUser,
        IDateTimeProvider clock,
        ISecretEncryptor encryptor,
        IOidcDiscoveryClient discovery,
        AccountAdminChangeLog changes,
        IBillingCapabilityFacts billing)
    {
        _billing = billing;
        _context = context;
        _changes = changes;
        _currentUser = currentUser;
        _clock = clock;
        _encryptor = encryptor;
        _discovery = discovery;
    }

    public async Task<Result<SsoProviderSaveDto>> Handle(SaveSsoProviderCommand request, CancellationToken cancellationToken)
    {
        var accountId = _currentUser.RequireAccountId();
        var userId = _currentUser.UserId;
        var now = _clock.UtcNow;

        var name = request.Name?.Trim();
        if (string.IsNullOrEmpty(name) || name.Length > AccountSsoSupport.MaxNameLength)
            throw AccountSsoSupport.Unprocessable(AccountSsoErrorCodes.InvalidName, "The provider needs a display name.");
        var issuer = AccountSsoSupport.NormalizeIssuer(request.IssuerUrl)
            ?? throw AccountSsoSupport.Unprocessable(AccountSsoErrorCodes.InvalidIssuer, "The issuer must be an https address without credentials, query or fragment.");
        var clientId = request.ClientId?.Trim();
        if (string.IsNullOrEmpty(clientId) || clientId.Length > AccountSsoSupport.MaxClientIdLength)
            throw AccountSsoSupport.Unprocessable(AccountSsoErrorCodes.InvalidClient, "The provider needs a client id.");
        var secret = string.IsNullOrWhiteSpace(request.ClientSecret) ? null : request.ClientSecret.Trim();

        var provider = await _context.AccountIdentityProviders.FirstOrDefaultAsync(p => p.AccountId == accountId, cancellationToken);
        if (provider is null && secret is null)
            throw AccountSsoSupport.Unprocessable(AccountSsoErrorCodes.ClientSecretRequired, "The provider needs a client secret.");

        // Fail closed (R-ACC-CONC): a competing save, or one that never read the provider, must not replace it silently.
        if (provider is not null && request.ExpectedVersion != provider.Version)
            throw new PreconditionFailedException(
                "The single sign-on provider changed since it was read.",
                expectedVersion: request.ExpectedVersion,
                currentVersion: provider.Version);

        // Keeping a working provider working (a new secret, a new name, fewer people) is not starting or widening it,
        // so it does not depend on the plan. Everything else does.
        var keepsWhatRuns = provider is { Status: AccountIdentityProvider.StatusActive }
            && provider.Issuer == issuer && provider.ClientId == clientId
            && (provider.JitProvisioningEnabled || !request.JitProvisioning);
        if (!keepsWhatRuns)
            await AccountSsoPlan.EnsureIncludedAsync(_billing, accountId, cancellationToken);

        // Read the document before changing anything: a refused replacement must leave the working provider alone.
        var discovery = await _discovery.DiscoverAsync(issuer, cancellationToken);
        if (!discovery.Succeeded && provider is not null && await IsSsoRequiredAsync(accountId, cancellationToken))
            throw new ConflictException(
                "Single sign-on is required: the provider cannot be replaced by one that does not validate.",
                AccountSsoErrorCodes.RequiredInUse);
        // Without the plan a provider that falls back to Draft could not be enabled again: keep the working one.
        if (!discovery.Succeeded && keepsWhatRuns && !await AccountSsoPlan.IsIncludedAsync(_billing, accountId, cancellationToken))
            throw AccountSsoSupport.Unprocessable(AccountSsoErrorCodes.InvalidIssuer, "The provider did not validate; the current setup is kept.");

        var protectedSecret = secret is null ? null : _encryptor.Protect(secret, AccountSsoSupport.ClientSecretPurpose);
        if (provider is null)
        {
            provider = AccountIdentityProvider.CreateOidc(accountId, name, issuer, clientId, protectedSecret!, request.JitProvisioning, userId, now);
            _context.AccountIdentityProviders.Add(provider);
        }
        else
        {
            provider.UpdateOidc(name, issuer, clientId, protectedSecret, request.JitProvisioning, userId, now);
        }

        if (discovery.Document is { } document)
            provider.MarkValidated(document.AuthorizationEndpoint, userId, now);
        else
            provider.MarkValidationFailed(discovery.Failure ?? OidcDiscoveryFailure.DocumentInvalid, userId, now);

        // The name and the public issuer only: the client id and secret stay out of the trail.
        _changes.Record(accountId, AccountAdminChangeKinds.SsoProviderSaved, $"{name} · {issuer}");
        return Result<SsoProviderSaveDto>.Success(new SsoProviderSaveDto(provider.Status, provider.ValidationError, provider.Version));
    }

    private Task<bool> IsSsoRequiredAsync(Guid accountId, CancellationToken cancellationToken) =>
        _context.AccountSettingsEntities.AsNoTracking().AnyAsync(
            s => s.AccountId == accountId && s.SettingKey == AccountSecuritySettingKeys.RequireSso
                && s.SettingValue == AccountSecuritySettingKeys.True, cancellationToken);
}
