using System.Text.Json;

namespace Notrelix.Application.Features.WorkManagement.Common.DTOs;

public record BoardItemSummaryDto(
    Guid Id,
    string Name,
    int MemberCount,
    List<BoardItemMemberDto> Members,
    List<BoardItemLabelDto> Labels,
    int ChecklistProgress, // e.g. 3/5
    int ChecklistTotal,
    int CommentCount,
    int AttachmentCount,
    string Position,
    DateTime CreatedAt,
    DateTime? UpdatedAt,
    long Version,
    // Board-scoped key ("WEB-12", or "12" on a board without prefix); null only for legacy data.
    string? ItemKey = null,
    Guid? ParentItemId = null,
    // Option id held by the board's Status field, and by its priority field.
    Guid? StatusOptionId = null,
    Guid? PriorityOptionId = null,
    DateTimeOffset? DueAt = null,
    DateTimeOffset? StartedAt = null,
    DateTimeOffset? CompletedAt = null,
    // Derived from non-archived child Items; null when the Item has none.
    BoardItemChildProgressDto? ChildProgress = null,
    // Stored values of the Board's custom fields (excluding Status and priority), by field id; empty values are omitted.
    Dictionary<string, JsonElement>? FieldValues = null,
    // Formula and Rollup results by field id, evaluated on this read and never stored.
    Dictionary<string, ComputedValueDto>? ComputedValues = null,
    // Derived: live, not-completed Items this Item is blocked by (Dependency links where it is the source).
    int OpenBlockerCount = 0,
    // Cover: a colour token or an image attachment id, shown as a "strip" or over the "full" card; all null when none.
    string? CoverColor = null,
    Guid? CoverAttachmentId = null,
    string? CoverStyle = null,
    // How the Item repeats ("daily", "weekdays", "weekly", "biweekly", "monthly"); null when it does not.
    string? RepeatRule = null,
    // Minutes before the due time for the reminder: -1 off, 0, 15, 60, 1440 (default), 2880, 10080.
    int ReminderOffsetMinutes = 1440,
    // Who last changed the Item (a user id); the client names them when a competing write is refused.
    Guid? UpdatedBy = null,
    string? UpdatedByName = null,
    // Key of the first open blocker on this Board (lowest key); null when none, or when every open blocker is on another Board.
    string? OpenBlockerKey = null,
    // Relation links by field id: the links the viewer is shown; a locked link carries no key or title.
    Dictionary<string, List<RelationLinkDto>>? RelationLinks = null,
    // Comments by someone else after the viewer's read boundary (UC-COL-G14): the card's unread dot.
    int UnreadCommentCount = 0
);

/// <summary>
/// Derived, read-only progress of an Item with child Items: <see cref="Done"/>
/// children whose status is in the done category over <see cref="Total"/>
/// non-archived children.
/// </summary>
public record BoardItemChildProgressDto(int Done, int Total);

/// <summary>
/// One Formula or Rollup result. <see cref="State"/> is <c>ok</c>, <c>empty</c> or <c>error</c>;
/// <see cref="ErrorCode"/> names the error (for example <c>divide-by-zero</c>, <c>unknown-field</c>).
/// </summary>
public record ComputedValueDto(string State, JsonElement? Value, string? ErrorCode);

/// <summary>
/// One link of a Relation field as the viewer sees it. A link to a board the viewer cannot read is <see cref="Locked"/>
/// with no key or title; its id is kept so the cell round-trips it unchanged.
/// </summary>
public record RelationLinkDto(Guid ItemId, string? ItemKey, string? Title, bool Locked);

public record BoardItemDto(
    Guid Id,
    Guid BoardId,
    Guid WorkspaceId,
    Guid GroupId,
    string Name,
    List<BoardItemMemberDto> Members,
    List<BoardItemLabelDto> Labels,
    List<ChecklistDto> Checklists,
    int CommentCount,
    int AttachmentCount,
    string Position,
    DateTime CreatedAt,
    DateTime? UpdatedAt,
    long Version,
    string? ItemKey = null,
    Guid? ParentItemId = null,
    Guid? StatusOptionId = null,
    Guid? PriorityOptionId = null,
    DateTimeOffset? DueAt = null,
    DateTimeOffset? StartedAt = null,
    DateTimeOffset? CompletedAt = null,
    BoardItemChildProgressDto? ChildProgress = null,
    bool IsArchived = false,
    // Who completed or archived the Item, with the display name resolved at read time.
    Guid? CompletedBy = null,
    string? CompletedByName = null,
    DateTimeOffset? ArchivedAt = null,
    Guid? ArchivedBy = null,
    string? ArchivedByName = null,
    // The item's Markdown description; null when it has none.
    string? DescriptionMd = null,
    Dictionary<string, JsonElement>? FieldValues = null,
    Dictionary<string, ComputedValueDto>? ComputedValues = null,
    // Cover: a colour token or an image attachment id, shown as a "strip" or over the "full" card; all null when none.
    string? CoverColor = null,
    Guid? CoverAttachmentId = null,
    string? CoverStyle = null,
    // How the Item repeats ("daily", "weekdays", "weekly", "biweekly", "monthly"); null when it does not.
    string? RepeatRule = null,
    // Minutes before the due time for the reminder: -1 off, 0, 15, 60, 1440 (default), 2880, 10080.
    int ReminderOffsetMinutes = 1440,
    // Who last changed the Item (a user id); the client names them when a competing write is refused.
    Guid? UpdatedBy = null,
    string? UpdatedByName = null,
    // Relation links by field id: the links the viewer is shown; a locked link carries no key or title.
    Dictionary<string, List<RelationLinkDto>>? RelationLinks = null
);

public record BoardItemMemberDto(Guid UserId, string Name, string? Avatar, DateTimeOffset AssignedAt);
public record BoardItemLabelDto(Guid LabelId, string? Name, string Color, long? Version = null);

public record BoardItemSlimDto(
    Guid Id,
    Guid GroupId,
    string Name,
    string Position,
    List<Guid> MemberIds,
    List<Guid> LabelIds,
    long Version);

/// <summary>The version a board item has after one write, so the next write in a chain can name it.</summary>
public record BoardItemVersionDto(long Version);

/// <summary>A sub-item as its parent lists it. <see cref="Done"/> is whether it is completed.</summary>
public record ChildItemDto(
    Guid Id,
    string? Key,
    string Title,
    bool Done,
    DateTimeOffset? DueAt,
    Guid? AssigneeUserId,
    string? AssigneeName,
    string Position,
    long Version);

public record ChildItemListDto(IReadOnlyList<ChildItemDto> Items);
