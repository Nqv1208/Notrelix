using global::Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Collaboration.Abstractions;
using Notrelix.Application.Features.Collaboration.RateLimits;
using Notrelix.Application.Features.Documents.Realtime;

namespace Notrelix.Application.Features.Collaboration.Reactions.Commands.AddPageCommentReaction;

/// <summary>Reacting to a page comment needs the same permission as commenting on the page (UC-COL-A11).</summary>
public record AddPageCommentReactionCommand(Guid PageId, Guid CommentId, string Emoji) : ICommand<Result>, IWriteRequest, IAuthenticatedRequest, IResourceScopedRequest, IRequirePermission
{
    public PermissionAction Action => PermissionAction.CreateComment;
    public ResourceRef Resource => ResourceRef.Create(ResourceKind.Create(ReactionCommentLookup.PageKind), PageId);
}

public class AddPageCommentReactionCommandValidator : AbstractValidator<AddPageCommentReactionCommand>
{
    public AddPageCommentReactionCommandValidator()
    {
        RuleFor(x => x.PageId).NotEmpty();
        RuleFor(x => x.CommentId).NotEmpty();
        RuleFor(x => x.Emoji).Must(ReactionPalette.Contains).WithMessage("Emoji is not in the reaction palette.");
    }
}

public class AddPageCommentReactionCommandHandler : IRequestHandler<AddPageCommentReactionCommand, Result>
{
    private readonly ICollaborationDbContext _context;
    private readonly ICurrentRequestContext _requestContext;
    private readonly IDateTimeProvider _dateTimeProvider;
    private readonly IReactionWriteLock _reactionLock;
    private readonly ICollaborationRateLimiter? _rateLimits;
    private readonly IIntegrationEventCollector? _events;

    public AddPageCommentReactionCommandHandler(
        ICollaborationDbContext context,
        ICurrentRequestContext requestContext,
        IDateTimeProvider dateTimeProvider,
        IReactionWriteLock reactionLock,
        ICollaborationRateLimiter? rateLimits = null,
        IIntegrationEventCollector? events = null)
    {
        _events = events;
        _context = context;
        _requestContext = requestContext;
        _dateTimeProvider = dateTimeProvider;
        _reactionLock = reactionLock;
        _rateLimits = rateLimits;
    }

    public async Task<Result> Handle(AddPageCommentReactionCommand request, CancellationToken ct)
    {
        var workspaceId = _requestContext.RequireWorkspaceId();
        // The same per-person budget as reactions on items (UC-COL-H05).
        if (_rateLimits is not null)
            await _rateLimits.RequireAsync(CollaborationRateLimitPolicy.React, workspaceId, _requestContext.UserId, ct);

        var comment = await ReactionCommentLookup.RequireOnPageAsync(_context, request.PageId, request.CommentId, ct);
        var changed = await ReactionCommentLookup.AddAsync(
            _context, _reactionLock, _requestContext.RequireAccountId(), workspaceId, _requestContext.UserId,
            comment, request.Emoji, _dateTimeProvider.UtcNow, ct);
        // An open page rereads its comments, so the chip reaches every reader (UC-COL-A11).
        if (changed)
            _events?.Add(PageRealtime.Changed(comment.AccountId, workspaceId, request.PageId, null, null, null, _dateTimeProvider.UtcNow));
        return Result.Success();
    }
}
