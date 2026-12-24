using Notrelix.Domain.Documents.Pages;
using Notrelix.Domain.WorkManagement.Items;
using Notrelix.Infrastructure.Data;

namespace Notrelix.Infrastructure.CrossContext.Collaboration.Comments;

/// <summary>
/// The one rule for which comment targets a published Collaboration fact may cover: a live, active Page of the readable Page set,
/// or a live, active Item of a Board in the readable Board set. Who may read a Page or a Board is decided by Governance before;
/// comment search and the comment activity counts share these sources, so neither can reach a target the other cannot.
/// </summary>
internal static class ReadableCommentTargets
{
    public static readonly ResourceKind PageKind = ResourceKind.Create("documents.page");
    public static readonly ResourceKind ItemKind = ResourceKind.Create("work-management.board-item");

    public static IQueryable<Page> Pages(ApplicationDbContext context, Guid workspaceId, IReadOnlyCollection<Guid> readablePageIds) =>
        context.Pages.AsNoTracking().Where(p => p.WorkspaceId == workspaceId
            && p.DeletedAt == null
            && p.Status != PageStatus.Archived
            && readablePageIds.Contains(p.Id));

    public static IQueryable<BoardItem> Items(ApplicationDbContext context, Guid workspaceId, IReadOnlyCollection<Guid> readableBoardIds) =>
        context.BoardItems.AsNoTracking().Where(i => i.WorkspaceId == workspaceId
            && i.DeletedAt == null
            && !i.IsArchived
            && readableBoardIds.Contains(i.BoardId));
}
