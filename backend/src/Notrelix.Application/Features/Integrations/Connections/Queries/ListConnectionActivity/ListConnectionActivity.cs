using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Integrations.Abstractions;

namespace Notrelix.Application.Features.Integrations.Connections.Queries.ListConnectionActivity;

/// <summary>
/// The activity of one connection, newest first, as a bounded cursor page (default 50, max 200). Read by the members who
/// manage integrations. History outlives the connection, so a disconnected connection's rows stay readable; a connection
/// of another workspace, or one that does not exist, is NotFound.
/// </summary>
public sealed record ListConnectionActivityQuery(Guid WorkspaceId, Guid ConnectionId, string? Cursor = null, int? Limit = null)
    : IQuery<Result<CursorPage<IntegrationActivityEntryDto>>>, IReadRequest, IWorkspaceRequest, IAuthenticatedRequest, IRequirePermission
{
    public const int DefaultLimit = 50;
    public const int MaxLimit = 200;

    public PermissionAction Action => PermissionAction.ManageIntegrations;
    public ResourceRef Resource => ResourceRef.Create(ResourceKind.Create("workspaces.workspace"), WorkspaceId);
}

public sealed class ListConnectionActivityQueryHandler
    : IRequestHandler<ListConnectionActivityQuery, Result<CursorPage<IntegrationActivityEntryDto>>>
{
    private readonly IIntegrationDbContext _context;
    private readonly IIntegrationConnectionActivityReader _reader;

    public ListConnectionActivityQueryHandler(IIntegrationDbContext context, IIntegrationConnectionActivityReader reader)
    {
        _context = context;
        _reader = reader;
    }

    public async Task<Result<CursorPage<IntegrationActivityEntryDto>>> Handle(ListConnectionActivityQuery request, CancellationToken ct)
    {
        await IntegrationConnectionLookup.RequireHistoryAsync(_context, request.WorkspaceId, request.ConnectionId, ct);

        var limit = request.Limit ?? ListConnectionActivityQuery.DefaultLimit;
        DateTimeOffset? afterAt = null;
        Guid? afterId = null;
        if (ConnectionKeysetCursor.TryDecode(request.Cursor, out var after))
        {
            afterAt = after.CreatedAt;
            afterId = after.Id;
        }

        var page = await _reader.ReadAsync(request.WorkspaceId, request.ConnectionId, afterAt, afterId, limit + 1, ct);
        var hasMore = page.Count > limit;
        var items = page.Take(limit).ToList();
        var nextCursor = hasMore ? ConnectionKeysetCursor.Encode(items[^1].OccurredAt, items[^1].Id) : null;

        return Result<CursorPage<IntegrationActivityEntryDto>>.Success(new CursorPage<IntegrationActivityEntryDto>(items, nextCursor));
    }
}

public sealed class ListConnectionActivityQueryValidator : AbstractValidator<ListConnectionActivityQuery>
{
    public ListConnectionActivityQueryValidator()
    {
        RuleFor(x => x.Limit)
            .InclusiveBetween(1, ListConnectionActivityQuery.MaxLimit)
            .When(x => x.Limit.HasValue);
        RuleFor(x => x.Cursor)
            .Must(c => ConnectionKeysetCursor.TryDecode(c, out _))
            .When(x => !string.IsNullOrEmpty(x.Cursor))
            .WithMessage("Cursor is not a valid activity cursor.");
    }
}
