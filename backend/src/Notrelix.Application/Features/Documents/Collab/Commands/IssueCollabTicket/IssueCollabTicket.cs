using global::Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Documents.Collab.Services;

namespace Notrelix.Application.Features.Documents.Collab.Commands.IssueCollabTicket;

/// <summary>
/// Mints the short-lived, single-use ticket a browser presents to the collab server. It is decided by the same
/// gates as reading the page (ViewPage, resource scope, tenancy; no access answers 404), then edit mode is
/// granted only when the page is active and the caller passes the UpdatePage decision. A page that is not live,
/// or an unhealthy shared document, issues nothing, and the client edits classic.
/// </summary>
public record IssueCollabTicketCommand(Guid PageId)
    : ICommand<Result<CollabTicketDto>>, IWriteRequest, IAuthenticatedRequest, IResourceScopedRequest, IRequirePermission
{
    public PermissionAction Action => PermissionAction.ViewPage;
    public ResourceRef Resource => ResourceRef.Create(ResourceKind.Create("documents.page"), PageId);
}

/// <param name="Ticket">Opaque; send it as the Hocuspocus auth token. Valid once, for <see cref="ExpiresAt"/>.</param>
/// <param name="Mode"><c>edit</c> or <c>view</c>: the editor must be read-only on view.</param>
public sealed record CollabTicketDto(
    string Ticket, string WebSocketUrl, DateTimeOffset ExpiresAt, string Mode, int Epoch, int SchemaVersion);

public sealed class IssueCollabTicketCommandValidator : AbstractValidator<IssueCollabTicketCommand>
{
    public IssueCollabTicketCommandValidator() => RuleFor(x => x.PageId).NotEmpty();
}

public sealed class IssueCollabTicketCommandHandler : IRequestHandler<IssueCollabTicketCommand, Result<CollabTicketDto>>
{
    private readonly CollabAccessResolver _access;
    private readonly ICollabTicketService _tickets;
    private readonly ICollabSettings _settings;
    private readonly ICurrentRequestContext _requestContext;
    private readonly IDateTimeProvider _time;
    private readonly IAuditService _audit;

    public IssueCollabTicketCommandHandler(
        CollabAccessResolver access,
        ICollabTicketService tickets,
        ICollabSettings settings,
        ICurrentRequestContext requestContext,
        IDateTimeProvider time,
        IAuditService audit)
    {
        _access = access;
        _tickets = tickets;
        _settings = settings;
        _requestContext = requestContext;
        _time = time;
        _audit = audit;
    }

    public async Task<Result<CollabTicketDto>> Handle(IssueCollabTicketCommand request, CancellationToken ct)
    {
        var access = await _access.ResolveAsync(request.PageId, ct)
            ?? throw new NotFoundException(nameof(Page), request.PageId);

        var now = _time.UtcNow;
        var expires = now.Add(_settings.TicketLifetime);
        var userId = _requestContext.UserId;
        var ticket = new CollabTicket(
            Guid.NewGuid().ToString("N"), access.PageId, userId, access.AccountId, access.WorkspaceId,
            access.Mode, access.Epoch, _settings.SchemaVersion, _requestContext.Name, expires);

        await _audit.RecordAsync(
            access.WorkspaceId, userId, CollabAuditActions.TicketIssued,
            ResourceRef.Create(ResourceKind.Create("documents.page"), access.PageId),
            AuditMetadata.Create(), AuditSeverity.Info, cancellationToken: ct);

        return Result<CollabTicketDto>.Success(new CollabTicketDto(
            _tickets.Issue(ticket), _settings.WebSocketUrl, expires, access.Mode, access.Epoch, _settings.SchemaVersion));
    }
}
