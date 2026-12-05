using global::Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Collaboration.Abstractions;
using Notrelix.Application.Features.Collaboration.Comments.Services;
using Notrelix.Application.Features.Collaboration.RateLimits;

namespace Notrelix.Application.Features.Collaboration.Reactions.Commands.AddReaction;

/// <summary>Reacting needs the same permission as commenting on the item the comment belongs to.</summary>
public record AddReactionCommand(Guid BoardItemId, Guid CommentId, string Emoji) : ICommand<Result>, IWriteRequest, IAuthenticatedRequest, IResourceScopedRequest, IRequirePermission
{
    public PermissionAction Action => PermissionAction.CreateComment;
    public ResourceRef Resource => ResourceRef.Create(ResourceKind.Create(ReactionCommentLookup.BoardItemKind), BoardItemId);
}

public class AddReactionCommandValidator : AbstractValidator<AddReactionCommand>
{
    public AddReactionCommandValidator()
    {
        RuleFor(x => x.BoardItemId).NotEmpty();
        RuleFor(x => x.CommentId).NotEmpty();
        RuleFor(x => x.Emoji).Must(ReactionPalette.Contains).WithMessage("Emoji is not in the reaction palette.");
    }
}

public class AddReactionCommandHandler : IRequestHandler<AddReactionCommand, Result>
{
    private readonly ICollaborationDbContext _context;
    private readonly ICurrentRequestContext _requestContext;
    private readonly IDateTimeProvider _dateTimeProvider;
    private readonly IReactionWriteLock _reactionLock;
    private readonly IBoardRealtimeNotifier? _realtime;
    private readonly ICollaborationRateLimiter? _rateLimits;
    private readonly ICollaborationTargetAvailability? _availability;

    public AddReactionCommandHandler(
        ICollaborationDbContext context,
        ICurrentRequestContext requestContext,
        IDateTimeProvider dateTimeProvider,
        IReactionWriteLock reactionLock,
        IBoardRealtimeNotifier? realtime = null,
        ICollaborationRateLimiter? rateLimits = null,
        ICollaborationTargetAvailability? availability = null)
    {
        _availability = availability;
        _realtime = realtime;
        _rateLimits = rateLimits;
        _context = context;
        _requestContext = requestContext;
        _dateTimeProvider = dateTimeProvider;
        _reactionLock = reactionLock;
    }

    public async Task<Result> Handle(AddReactionCommand request, CancellationToken ct)
    {
        // 60 reactions a minute for one person in one Workspace (UC-COL-H05).
        if (_rateLimits is not null)
            await _rateLimits.RequireAsync(CollaborationRateLimitPolicy.React, _requestContext.RequireWorkspaceId(), _requestContext.UserId, ct);
        if (_availability is not null) await _availability.RequireAsync(request.Resource, true, ct);
        var response = await HandleCore(request, ct);
        if (_realtime is not null) await _realtime.NotifyAsync(request, response, ct);
        return response;
    }

    private async Task<Result> HandleCore(AddReactionCommand request, CancellationToken ct)
    {
        var workspaceId = _requestContext.RequireWorkspaceId();
        var accountId = _requestContext.RequireAccountId();
        var userId = _requestContext.UserId;

        var comment = await ReactionCommentLookup.RequireOnItemAsync(_context, request.BoardItemId, request.CommentId, ct);
        // Concurrent adds serialize on the lock, so a racing duplicate is the same no-op as a repeat click (UC-COL-A09).
        await ReactionCommentLookup.AddAsync(
            _context, _reactionLock, accountId, workspaceId, userId, comment, request.Emoji, _dateTimeProvider.UtcNow, ct);
        return Result.Success();
    }
}
