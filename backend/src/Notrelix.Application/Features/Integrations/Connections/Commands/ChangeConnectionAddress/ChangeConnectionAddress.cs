using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Integrations.Abstractions;

namespace Notrelix.Application.Features.Integrations.Connections.Commands.ChangeConnectionAddress;

/// <summary>
/// Changes the address an outgoing webhook delivers to (UC-INT-D01). The connection must be Active or Paused. The new address
/// goes through the same policy as connecting; the signing secret is not touched and is not in the answer. The same address
/// is a no-op; a stale ExpectedVersion is refused by the pipeline. Permission: ManageIntegrations, as for connecting.
/// </summary>
public sealed record ChangeConnectionAddressCommand(Guid WorkspaceId, Guid ConnectionId, string Url, long ExpectedVersion)
    : ICommand<Result<IntegrationConnectionDto>>, IWriteRequest, IAuthenticatedRequest, IWorkspaceRequest, IRequirePermission, IExpectedVersionRequest
{
    public PermissionAction Action => PermissionAction.ManageIntegrations;
    public ResourceRef Resource => ResourceRef.Create(ResourceKind.Create("workspaces.workspace"), WorkspaceId);
    long IExpectedVersionRequest.ExpectedVersion => ExpectedVersion;
    ResourceRef IExpectedVersionRequest.Resource => ResourceRef.Create(ResourceKind.Create("integrations.connection"), ConnectionId, WorkspaceId);
}

public sealed class ChangeConnectionAddressCommandValidator : AbstractValidator<ChangeConnectionAddressCommand>
{
    public ChangeConnectionAddressCommandValidator()
    {
        RuleFor(x => x.ExpectedVersion).GreaterThan(0);
    }
}

public sealed class ChangeConnectionAddressCommandHandler : IRequestHandler<ChangeConnectionAddressCommand, Result<IntegrationConnectionDto>>
{
    private readonly IIntegrationDbContext _context;
    private readonly IWebhookTargetPolicy _policy;
    private readonly ICurrentRequestContext _requestContext;
    private readonly IDateTimeProvider _clock;
    private readonly IAuditService _audit;

    public ChangeConnectionAddressCommandHandler(
        IIntegrationDbContext context,
        IWebhookTargetPolicy policy,
        ICurrentRequestContext requestContext,
        IDateTimeProvider clock,
        IAuditService audit)
    {
        _context = context;
        _policy = policy;
        _requestContext = requestContext;
        _clock = clock;
        _audit = audit;
    }

    public async Task<Result<IntegrationConnectionDto>> Handle(ChangeConnectionAddressCommand request, CancellationToken cancellationToken)
    {
        var connection = await IntegrationConnectionLookup.RequireAsync(
            _context, request.WorkspaceId, request.ConnectionId, cancellationToken);

        if (connection.Provider != IntegrationProvider.Webhook
            || connection.Status is not (IntegrationConnectionStatus.Active or IntegrationConnectionStatus.Paused))
        {
            return Result<IntegrationConnectionDto>.Failure(new ApplicationError(
                "integrations.webhook.address.connection-state",
                "The address can be changed only for an active or paused outgoing webhook.",
                ApplicationErrorType.BusinessRule));
        }

        var url = request.Url?.Trim() ?? string.Empty;
        var refusal = _policy.Validate(url);
        if (refusal is not null)
        {
            return Result<IntegrationConnectionDto>.Failure(new ApplicationError(
                "integrations.webhook.url-refused", refusal, ApplicationErrorType.Validation, "url"));
        }

        if (string.Equals(connection.TargetUrl, url, StringComparison.Ordinal))
        {
            return Result<IntegrationConnectionDto>.Success(IntegrationConnectionMapper.ToDto(connection));
        }

        var taken = await _context.IntegrationConnections
            .AsNoTracking()
            .AnyAsync(c => c.WorkspaceId == request.WorkspaceId
                && c.Id != connection.Id
                && c.Provider == IntegrationProvider.Webhook
                && c.DeletedAt == null
                && c.Status != IntegrationConnectionStatus.Revoked
                && c.TargetUrl == url, cancellationToken);
        if (taken)
        {
            return Result<IntegrationConnectionDto>.Failure(new ApplicationError(
                "integrations.webhook.already-connected",
                "This address is already connected in the workspace.",
                ApplicationErrorType.Conflict,
                "url"));
        }

        connection.ChangeTargetUrl(url, _requestContext.UserId, _clock.UtcNow);
        await IntegrationConnectionAudit.RecordAsync(
            _audit, request.WorkspaceId, _requestContext.UserId, connection, IntegrationConnectionAudit.AddressChanged, cancellationToken);

        return Result<IntegrationConnectionDto>.Success(IntegrationConnectionMapper.ToDto(connection));
    }
}
