using System.Text.Json;
using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Billing.Public.Facts;
using Notrelix.Application.Features.Integrations.Abstractions;
using Notrelix.Application.Features.Integrations.Public.Secrets;

namespace Notrelix.Application.Features.Integrations.Connections.Commands.CompleteIntegrationAuthorization;

/// <summary>
/// The provider sent the member back with a code: the backend redeems it, stores the tokens encrypted
/// behind the secret store (never logged, never returned) and records the connection. The signed `state`
/// must name this member, this workspace and this provider. An active connection of the provider is
/// reauthorized instead of duplicated.
/// </summary>
public record CompleteIntegrationAuthorizationCommand(Guid WorkspaceId, string Provider, string Code, string State)
    : ICommand<Result<IntegrationConnectionDto>>, IWriteRequest, IAuthenticatedRequest, IWorkspaceRequest, IRequirePermission
{
    public PermissionAction Action => PermissionAction.ManageIntegrations;
    public ResourceRef Resource => ResourceRef.Create(ResourceKind.Create("workspaces.workspace"), WorkspaceId);
}

/// <summary>
/// The failure that says the provider account is not the one used before: nothing was stored, and the two names
/// travel in the error's target so the callback can show the member both before they confirm.
/// </summary>
public static class IntegrationAccountChange
{
    public const string Code = "integrations.authorization.account-changed";

    public sealed record Names(string Previous, string Next);

    public static ApplicationError Error(string previous, string next)
        => new(Code, "The provider account is not the one used before.", ApplicationErrorType.BusinessRule, $"{previous}\n{next}");

    public static Names? TryRead(Result result)
    {
        var error = result.TypedErrors.FirstOrDefault(e => e.Code == Code);
        var parts = error?.Target?.Split('\n', 2);
        return parts is { Length: 2 } ? new Names(parts[0], parts[1]) : null;
    }
}

public class CompleteIntegrationAuthorizationCommandHandler
    : IRequestHandler<CompleteIntegrationAuthorizationCommand, Result<IntegrationConnectionDto>>
{
    private readonly IIntegrationDbContext _context;
    private readonly IIntegrationSecretStore _secretStore;
    private readonly IIntegrationOAuthClient _client;
    private readonly IIntegrationOAuthStateProtector _stateProtector;
    private readonly IIntegrationProviderSettings _settings;
    private readonly ICurrentRequestContext _requestContext;
    private readonly IDateTimeProvider _clock;
    private readonly IAuditService _audit;
    private readonly IBillingCapabilityFacts _billing;

    public CompleteIntegrationAuthorizationCommandHandler(
        IIntegrationDbContext context,
        IIntegrationSecretStore secretStore,
        IIntegrationOAuthClient client,
        IIntegrationOAuthStateProtector stateProtector,
        IIntegrationProviderSettings settings,
        ICurrentRequestContext requestContext,
        IDateTimeProvider clock,
        IAuditService audit,
        IBillingCapabilityFacts billing)
    {
        _billing = billing;
        _audit = audit;
        _context = context;
        _secretStore = secretStore;
        _client = client;
        _stateProtector = stateProtector;
        _settings = settings;
        _requestContext = requestContext;
        _clock = clock;
    }

    public async Task<Result<IntegrationConnectionDto>> Handle(
        CompleteIntegrationAuthorizationCommand request, CancellationToken cancellationToken)
    {
        var actorId = _requestContext.UserId;
        var entry = IntegrationCatalog.Find(request.Provider);
        var state = _stateProtector.Unprotect(request.State);
        if (entry is null
            || entry.Method != IntegrationConnectMethod.OAuth
            || state is null
            || !string.Equals(state.ProviderKey, entry.Key, StringComparison.Ordinal)
            || state.WorkspaceId != request.WorkspaceId
            || state.UserId != actorId)
        {
            return Failure("integrations.authorization.invalid-state", "The authorization request is not valid or has expired.");
        }

        if (!_settings.IsConfigured(entry.Provider))
        {
            return Failure("integrations.provider.not-configured", "The provider is not configured.");
        }

        var tokens = await _client.ExchangeCodeAsync(entry.Provider, request.Code, state.RedirectUri, request.State, cancellationToken);
        if (tokens is null)
        {
            return Failure("integrations.authorization.refused", "The provider did not accept the authorization.");
        }

        var now = _clock.UtcNow;
        var accessTokenExpiresAt = IntegrationTokenExpiry.At(now, tokens.ExpiresInSeconds);
        var accountId = _requestContext.RequireAccountId();

        var connection = await _context.IntegrationConnections.Include(c => c.Scopes).FirstOrDefaultAsync(c =>
            c.WorkspaceId == request.WorkspaceId
            && c.Provider == entry.Provider
            && c.DeletedAt == null
            && c.Status != IntegrationConnectionStatus.Revoked, cancellationToken);

        // B06/C04: a different provider account than the one used before is only taken after the member confirmed it.
        // The comparison is with the live connection, or with the last disconnected one when none is live; an account
        // the provider did not name on either side cannot be compared and is accepted as before.
        var previous = connection ?? await _context.IntegrationConnections
            .Where(c => c.WorkspaceId == request.WorkspaceId
                && c.Provider == entry.Provider
                && c.DeletedAt == null
                && c.Status == IntegrationConnectionStatus.Revoked)
            .OrderByDescending(c => c.UpdatedAt)
            .FirstOrDefaultAsync(cancellationToken);
        var changed = previous?.ProviderAccountId is { } before
            && tokens.ProviderAccountId is { } after
            && !string.Equals(before, after, StringComparison.OrdinalIgnoreCase);
        if (changed && !state.AcceptAccountChange)
        {
            return Result<IntegrationConnectionDto>.Failure(IntegrationAccountChange.Error(
                previous!.ProviderAccountName ?? previous.ProviderAccountId!,
                tokens.ProviderAccountName ?? tokens.ProviderAccountId!));
        }

        // A reauthorization or an account change keeps its slot; only a connection with no live predecessor needs room,
        // and it is asked before the tokens are stored so a refusal leaves no secret behind.
        if (connection is null)
            await IntegrationPlanLimit.EnsureRoomAsync(_billing, accountId, request.WorkspaceId, cancellationToken);

        var tokenSet = JsonSerializer.Serialize(new { accessToken = tokens.AccessToken, refreshToken = tokens.RefreshToken });
        var secretReference = SecretRef.Create(await _secretStore.StoreAsync(tokenSet, cancellationToken));

        if (changed && connection is not null)
        {
            // The old account's connection is not revived: it ends here, like any disconnect (its grant is revoked and its secret destroyed).
            var bindings = await _context.CalendarIntegrations
                .Where(ci => ci.ConnectionId == connection.Id && ci.IsActive && ci.DeletedAt == null)
                .ToListAsync(cancellationToken);
            foreach (var binding in bindings) binding.Deactivate(actorId, now);
            connection.Disconnect(actorId, now);
            await IntegrationConnectionAudit.RecordAsync(
                _audit, request.WorkspaceId, actorId, connection, IntegrationConnectionAudit.Disconnected, cancellationToken,
                new { reason = "account-changed" });
            connection = null;
        }

        string version;
        var action = connection is null ? IntegrationConnectionAudit.Connected : IntegrationConnectionAudit.Reauthorized;
        if (connection is null)
        {
            connection = IntegrationConnection.Create(
                accountId, request.WorkspaceId, entry.Provider, actorId, now, tokens.ProviderAccountId,
                expiresAt: accessTokenExpiresAt, providerAccountName: tokens.ProviderAccountName);
            version = "1";
            connection.RotateAccessToken(version, secretReference, accessTokenExpiresAt, actorId, now);
            _context.IntegrationConnections.Add(connection);
        }
        else
        {
            version = (int.Parse(connection.CurrentSecretVersion ?? "0") + 1).ToString();
            if (connection.Status is IntegrationConnectionStatus.Expired or IntegrationConnectionStatus.Error)
            {
                connection.Reconnect(tokens.ProviderAccountId, accessTokenExpiresAt, actorId, now, tokens.ProviderAccountName);
            }

            connection.RotateAccessToken(version, secretReference, accessTokenExpiresAt, actorId, now);
        }

        _context.IntegrationSecretVersions.Add(IntegrationSecretVersion.Create(connection.Id, version, secretReference, now));
        // The new token carries exactly these scopes: one the member did not approve again is gone (UC-INT-C05).
        foreach (var gone in connection.Scopes.Where(s => !tokens.Scopes.Contains(s.Scope)).ToList())
            connection.RemoveScope(gone.Scope, actorId, now);
        foreach (var scope in tokens.Scopes) connection.AddScope(scope, actorId, now);
        await IntegrationConnectionAudit.RecordAsync(_audit, request.WorkspaceId, actorId, connection, action, cancellationToken);

        return Result<IntegrationConnectionDto>.Success(IntegrationConnectionMapper.ToDto(connection));
    }

    private static Result<IntegrationConnectionDto> Failure(string code, string message)
        => Result<IntegrationConnectionDto>.Failure(new ApplicationError(code, message, ApplicationErrorType.BusinessRule));
}
