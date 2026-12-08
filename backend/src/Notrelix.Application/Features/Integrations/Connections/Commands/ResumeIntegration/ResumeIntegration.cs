using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Integrations.Abstractions;

namespace Notrelix.Application.Features.Integrations.Connections.Commands.ResumeIntegration;

public record ResumeIntegrationCommand(Guid WorkspaceId, Guid ConnectionId)
    : ICommand<Result<IntegrationConnectionDto>>, IWriteRequest, IAuthenticatedRequest, IWorkspaceRequest, IRequirePermission
{
    public PermissionAction Action => PermissionAction.ManageIntegrations;
    public ResourceRef Resource => ResourceRef.Create(ResourceKind.Create("workspaces.workspace"), WorkspaceId);
}

public class ResumeIntegrationCommandHandler : IRequestHandler<ResumeIntegrationCommand, Result<IntegrationConnectionDto>>
{
    private readonly IIntegrationDbContext _context;
    private readonly ICurrentRequestContext _requestContext;
    private readonly IDateTimeProvider _clock;
    private readonly IAuditService _audit;

    public ResumeIntegrationCommandHandler(
        IIntegrationDbContext context, ICurrentRequestContext requestContext, IDateTimeProvider clock, IAuditService audit)
    {
        _context = context;
        _requestContext = requestContext;
        _clock = clock;
        _audit = audit;
    }

    public async Task<Result<IntegrationConnectionDto>> Handle(ResumeIntegrationCommand request, CancellationToken cancellationToken)
    {
        var connection = await IntegrationConnectionLookup.RequireAsync(_context, request.WorkspaceId, request.ConnectionId, cancellationToken);
        var wasPaused = connection.Status == IntegrationConnectionStatus.Paused;
        connection.Resume(_requestContext.UserId, _clock.UtcNow);
        if (wasPaused)
        {
            await IntegrationConnectionAudit.RecordAsync(
                _audit, request.WorkspaceId, _requestContext.UserId, connection, IntegrationConnectionAudit.Resumed, cancellationToken);
        }

        return Result<IntegrationConnectionDto>.Success(IntegrationConnectionMapper.ToDto(connection));
    }
}
