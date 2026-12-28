using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.WorkManagement.Abstractions;

namespace Notrelix.Application.Features.WorkManagement.BoardItems.Commands.UpdateBoardItem;

[IdempotencyOperation("work-management.board-items.update-board-item.v1")]
public record UpdateBoardItemCommand(Guid BoardItemId, string? Title, DateTime? DueDate, DateTime? StartDate, long ExpectedVersion, string? DescriptionMd = null, bool ClearDueDate = false, bool ClearStartDate = false) : ICommand<Result>, IWriteRequest, IIdempotentRequest, IAuthenticatedRequest, IResourceScopedRequest, IRequirePermission, IExpectedVersionRequest
{
    public PermissionAction Action => PermissionAction.UpdateItem;
    public ResourceRef Resource => ResourceRef.Create(ResourceKind.Create("work-management.board-item"), BoardItemId);
}

public class UpdateBoardItemCommandHandler : IRequestHandler<UpdateBoardItemCommand, Result>
{
    private readonly IWorkManagementDbContext _context;
    private readonly ICurrentUser _currentUser;
    private readonly IDateTimeProvider _timeProvider;
    private readonly IBoardRealtimeNotifier? _realtime;

    public UpdateBoardItemCommandHandler(
        IWorkManagementDbContext context,
        ICurrentUser currentUser,
        IDateTimeProvider timeProvider,
        IBoardRealtimeNotifier? realtime = null)
    {
        _realtime = realtime;
        _context = context;
        _currentUser = currentUser;
        _timeProvider = timeProvider;
    }

    public async Task<Result> Handle(UpdateBoardItemCommand request, CancellationToken ct)
    {
        var response = await HandleCore(request, ct);
        if (_realtime is not null) await _realtime.NotifyAsync(request, response, ct);
        return response;
    }

    private async Task<Result> HandleCore(UpdateBoardItemCommand request, CancellationToken ct)
    {
        var card = await _context.BoardItems
            .FirstOrDefaultAsync(c => c.Id == request.BoardItemId && c.DeletedAt == null, ct);
        if (card is null) throw new NotFoundException(nameof(BoardItem), request.BoardItemId);

        var now = _timeProvider.UtcNow;

        if (request.Title is not null) card.Rename(request.Title, _currentUser.UserId, now);
        if (request.DescriptionMd is not null) card.SetDescription(request.DescriptionMd, _currentUser.UserId, now);
        if (request.DueDate.HasValue || request.StartDate.HasValue || request.ClearDueDate || request.ClearStartDate)
        {
            var start = request.ClearStartDate ? null
                : request.StartDate.HasValue ? new DateTimeOffset(request.StartDate.Value, TimeSpan.Zero) : card.StartedAt;
            var due = request.ClearDueDate ? null
                : request.DueDate.HasValue ? new DateTimeOffset(request.DueDate.Value, TimeSpan.Zero) : card.DueAt;
            card.SetTimeline(start, due, _currentUser.UserId, now);
        }

        // A next change made right after this one names the version it left.
        return VersionedResult.Success(card.Version);
    }
}
