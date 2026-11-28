namespace Notrelix.Domain.Collaboration.ReadStates;

public class ResourceReadState : Entity, IWorkspaceScoped
{
    public Guid AccountId { get; private set; }
    public Guid WorkspaceId { get; private set; }
    public Guid UserId { get; private set; }
    public string ResourceKind { get; private set; } = null!;
    public Guid ResourceId { get; private set; }
    public DateTimeOffset? LastReadAt { get; private set; }
    public Guid? LastReadCommentId { get; private set; }
    public int UnreadCount { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    private ResourceReadState() : base() { }

    public static ResourceReadState Create(
        Guid accountId,
        Guid workspaceId,
        Guid userId,
        ResourceRef target,
        DateTimeOffset createdAt)
    {
        Guard.NotEmpty(accountId);
        Guard.NotEmpty(workspaceId);
        Guard.NotEmpty(userId);

        return new ResourceReadState
        {
            AccountId = accountId,
            WorkspaceId = workspaceId,
            UserId = userId,
            ResourceKind = target.Kind.ToString(),
            ResourceId = target.ResourceId,
            UnreadCount = 0,
            UpdatedAt = createdAt,
            CreatedAt = createdAt
        };
    }

    public void MarkAsRead(DateTimeOffset readAt, Guid? lastCommentId = null)
    {
        LastReadAt = readAt;
        LastReadCommentId = lastCommentId;
        UnreadCount = 0;
        UpdatedAt = readAt;
    }

    /// <summary>
    /// Moves the read boundary to a comment the person has seen (UC-COL-G14, Lead decision L17). The boundary is the
    /// comment's creation time and only moves forward: marking an older comment read changes nothing.
    /// </summary>
    /// <returns>Whether the boundary moved.</returns>
    public bool AdvanceTo(Guid commentId, DateTimeOffset commentCreatedAt, DateTimeOffset now)
    {
        Guard.NotEmpty(commentId);
        if (LastReadAt is { } boundary && commentCreatedAt <= boundary) return false;

        LastReadAt = commentCreatedAt;
        LastReadCommentId = commentId;
        UnreadCount = 0;
        UpdatedAt = now;
        return true;
    }

    public void IncrementUnread(DateTimeOffset now)
    {
        UnreadCount++;
        UpdatedAt = now;
    }
}
