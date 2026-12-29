using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Billing.Public.Facts;
using Notrelix.Application.Features.Integrations.Abstractions;

namespace Notrelix.Application.Features.Integrations.Connections.Queries.StartIntegrationAuthorization;

/// <summary>
/// The provider's authorization page for the workspace: the address the member's browser goes to.
/// Nothing is stored; the `state` is a signed, short-lived token naming the member and workspace.
/// A provider without a client id and secret in configuration cannot be connected.
/// </summary>
public record StartIntegrationAuthorizationQuery(
    Guid WorkspaceId, string Provider, string CallbackBaseUrl, bool AcceptAccountChange = false)
    : IQuery<Result<IntegrationAuthorizationDto>>, IAuthenticatedRequest, IReadRequest, IWorkspaceRequest, IRequirePermission
{
    public PermissionAction Action => PermissionAction.ManageIntegrations;
    public ResourceRef Resource => ResourceRef.Create(ResourceKind.Create("workspaces.workspace"), WorkspaceId);
}

public static class IntegrationCallback
{
    public static string RedirectUri(string callbackBaseUrl, string providerKey)
        => $"{callbackBaseUrl.TrimEnd('/')}/api/v1/integrations/{providerKey}/callback";
}

public class StartIntegrationAuthorizationQueryHandler
    : IRequestHandler<StartIntegrationAuthorizationQuery, Result<IntegrationAuthorizationDto>>
{
    private readonly IIntegrationProviderSettings _settings;
    private readonly IIntegrationOAuthClient _client;
    private readonly IIntegrationOAuthStateProtector _state;
    private readonly ICurrentRequestContext _requestContext;
    private readonly IIntegrationDbContext _context;
    private readonly IBillingCapabilityFacts _billing;

    public StartIntegrationAuthorizationQueryHandler(
        IIntegrationProviderSettings settings,
        IIntegrationOAuthClient client,
        IIntegrationOAuthStateProtector state,
        ICurrentRequestContext requestContext,
        IIntegrationDbContext context,
        IBillingCapabilityFacts billing)
    {
        _context = context;
        _billing = billing;
        _settings = settings;
        _client = client;
        _state = state;
        _requestContext = requestContext;
    }

    public async Task<Result<IntegrationAuthorizationDto>> Handle(
        StartIntegrationAuthorizationQuery request, CancellationToken cancellationToken)
    {
        if (IntegrationCatalog.IsComingSoon(request.Provider))
        {
            return Result<IntegrationAuthorizationDto>.Failure(new ApplicationError(
                "integrations.provider.coming-soon", "The provider is not available yet.", ApplicationErrorType.BusinessRule));
        }

        var entry = IntegrationCatalog.Find(request.Provider);
        if (entry is null || entry.Method != IntegrationConnectMethod.OAuth)
        {
            return Result<IntegrationAuthorizationDto>.Failure(new ApplicationError(
                "integrations.provider.unknown", "The provider cannot be connected this way.", ApplicationErrorType.NotFound));
        }

        if (!_settings.IsConfigured(entry.Provider))
        {
            return Result<IntegrationAuthorizationDto>.Failure(new ApplicationError(
                "integrations.provider.not-configured", "The provider is not configured.", ApplicationErrorType.BusinessRule));
        }

        // Refuse before the member is sent to the provider; a provider already connected is reauthorized and needs no slot.
        var connected = await _context.IntegrationConnections.AsNoTracking().AnyAsync(c =>
            c.WorkspaceId == request.WorkspaceId
            && c.Provider == entry.Provider
            && c.DeletedAt == null
            && c.Status != IntegrationConnectionStatus.Revoked, cancellationToken);
        if (!connected)
            await IntegrationPlanLimit.EnsureRoomAsync(_billing, _requestContext.RequireAccountId(), request.WorkspaceId, cancellationToken);

        var redirectUri = IntegrationCallback.RedirectUri(request.CallbackBaseUrl, entry.Key);
        var state = _state.Protect(new IntegrationOAuthState(entry.Key, request.WorkspaceId, _requestContext.UserId, redirectUri, request.AcceptAccountChange));
        var url = _client.BuildAuthorizeUrl(entry.Provider, redirectUri, state);
        return Result<IntegrationAuthorizationDto>.Success(new IntegrationAuthorizationDto(url));
    }
}
