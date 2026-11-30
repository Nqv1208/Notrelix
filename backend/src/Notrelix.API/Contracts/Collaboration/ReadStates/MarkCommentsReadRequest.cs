namespace Notrelix.API.Contracts.Collaboration.ReadStates;

/// <param name="UpToCommentId">The newest comment the caller has seen; an older one leaves the boundary where it is.</param>
public record MarkCommentsReadRequest(Guid UpToCommentId);
