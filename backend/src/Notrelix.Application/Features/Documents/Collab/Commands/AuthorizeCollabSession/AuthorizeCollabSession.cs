using global::Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Documents.Collab.Services;

namespace Notrelix.Application.Features.Documents.Collab.Commands.AuthorizeCollabSession;

/// <summary>
/// Opens one collab socket: runs as the person named by an already verified ticket, re-checks ViewPage and
/// UpdatePage now (not the mode the ticket was minted with), requires the ticket's epoch and schema version to
/// be the current ones, and records the session. The audit row is why this is a write.
/// </summary>
public record AuthorizeCollabSessionCommand(Guid PageId, int TicketEpoch, int TicketSchemaVersion, string TicketMode)
    : ICommand<Result<CollabAccess>>, IWriteRequest, IAuthenticatedRequest, IResourceScopedRequest, IRequirePermission
{
    public PermissionAction Action => PermissionAction.ViewPage;
    public ResourceRef Resource => ResourceRef.Create(ResourceKind.Create("documents.page"), PageId);
}

public sealed class AuthorizeCollabSessionCommandValidator : AbstractValidator<AuthorizeCollabSessionCommand>
{
    public AuthorizeCollabSessionCommandValidator() => RuleFor(x => x.PageId).NotEmpty();
}

public sealed class AuthorizeCollabSessionCommandHandler : IRequestHandler<AuthorizeCollabSessionCommand, Result<CollabAccess>>
{
    private readonly CollabAccessResolver _access;
    private readonly ICollabSettings _settings;
    private readonly ICurrentRequestContext _requestContext;
    private readonly IAuditService _audit;

    public AuthorizeCollabSessionCommandHandler(
        CollabAccessResolver access, ICollabSettings settings, ICurrentRequestContext requestContext, IAuditService audit)
    {
        _access = access;
        _settings = settings;
        _requestContext = requestContext;
        _audit = audit;
    }

    public async Task<Result<CollabAccess>> Handle(AuthorizeCollabSessionCommand request, CancellationToken ct)
    {
        var access = await _access.ResolveAsync(request.PageId, ct)
            ?? throw new NotFoundException(nameof(Page), request.PageId);

        // A client of an older generation or an older editor schema must reload, not write: the Yjs binding deletes
        // nodes its own schema cannot represent for every replica.
        if (request.TicketEpoch != access.Epoch || request.TicketSchemaVersion != _settings.SchemaVersion)
            throw new NotFoundException(nameof(Page), request.PageId);

        // The ticket can only ask for less than the person has now, never more.
        var mode = request.TicketMode == CollabModes.Edit && access.Mode == CollabModes.Edit ? CollabModes.Edit : CollabModes.View;
        await _audit.RecordAsync(
            access.WorkspaceId, _requestContext.UserId, CollabAuditActions.SessionAuthorized,
            ResourceRef.Create(ResourceKind.Create("documents.page"), access.PageId),
            AuditMetadata.Create(), AuditSeverity.Info, cancellationToken: ct);
        return Result<CollabAccess>.Success(access with { Mode = mode });
    }
}
