using global::Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Collaboration.Abstractions;
using Notrelix.Application.Features.Documents.Realtime;

namespace Notrelix.Application.Features.Collaboration.Reactions.Commands.RemovePageCommentReaction;

/// <summary>Withdrawing one's own reaction to a page comment needs the same permission as commenting on the page.</summary>
public record RemovePageCommentReactionCommand(Guid PageId, Guid CommentId, string Emoji) : ICommand<Result>, IWriteRequest, IAuthenticatedRequest, IResourceScopedRequest, IRequirePermission
{
    public PermissionAction Action => PermissionAction.CreateComment;
    public ResourceRef Resource => ResourceRef.Create(ResourceKind.Create(ReactionCommentLookup.PageKind), PageId);
}

public class RemovePageCommentReactionCommandValidator : AbstractValidator<RemovePageCommentReactionCommand>
{
    public RemovePageCommentReactionCommandValidator()
    {
        RuleFor(x => x.PageId).NotEmpty();
        RuleFor(x => x.CommentId).NotEmpty();
        RuleFor(x => x.Emoji).Must(ReactionPalette.Contains).WithMessage("Emoji is not in the reaction palette.");
    }
}

public class RemovePageCommentReactionCommandHandler : IRequestHandler<RemovePageCommentReactionCommand, Result>
{
    private readonly ICollaborationDbContext _context;
    private readonly ICurrentUser _currentUser;
    private readonly IDateTimeProvider _dateTimeProvider;
    private readonly IIntegrationEventCollector? _events;

    public RemovePageCommentReactionCommandHandler(ICollaborationDbContext context, ICurrentUser currentUser, IDateTimeProvider dateTimeProvider, IIntegrationEventCollector? events = null)
    {
        _events = events;
        _context = context;
        _currentUser = currentUser;
        _dateTimeProvider = dateTimeProvider;
    }

    public async Task<Result> Handle(RemovePageCommentReactionCommand request, CancellationToken ct)
    {
        var comment = await ReactionCommentLookup.RequireOnPageAsync(_context, request.PageId, request.CommentId, ct);
        var changed = await ReactionCommentLookup.RemoveAsync(_context, _currentUser.UserId, comment, request.Emoji, _dateTimeProvider.UtcNow, ct);
        if (changed)
            _events?.Add(PageRealtime.Changed(comment.AccountId, comment.WorkspaceId, request.PageId, null, null, null, _dateTimeProvider.UtcNow));
        return Result.Success();
    }
}
