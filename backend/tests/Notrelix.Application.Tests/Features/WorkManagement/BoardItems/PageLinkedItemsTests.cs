using Notrelix.Application.Features.Governance.Public.Visibility;
using Notrelix.Application.Features.WorkManagement.BoardItems.Queries.ListPageLinkedItems;

namespace Notrelix.Application.Tests.Features.WorkManagement.BoardItems;

public class PageLinkedItemsTests : WorkManagementHandlerTestBase
{
    private readonly Mock<IResourceVisibility> _visibility = new();
    private static readonly ResourceKind PageKind = ResourceKind.Create("documents.page");

    private BoardItemLink PageLink(BoardItem item, Guid pageId, DateTimeOffset at, Guid? workspaceId = null) =>
        BoardItemLink.Create(
            TestAccountId, workspaceId ?? TestWorkspaceId, item.BoardId, item.Id,
            ResourceRef.Create(PageKind, pageId, workspaceId ?? TestWorkspaceId), BoardItemLinkType.Reference, TestUserId, at);

    private ListPageLinkedItemsQueryHandler Handler() => new(DbContextMock.Object, RequestContextMock.Object, _visibility.Object);

    private void VisibleBoards(params Guid[] boardIds) =>
        _visibility.Setup(v => v.VisibleBoardIdsAsync(TestWorkspaceId, TestUserId, It.IsAny<CancellationToken>())).ReturnsAsync(boardIds);

    [Fact]
    public async Task List_NamesOnlyItemsOnBoardsTheCallerMaySee_AndCountsHiddenAndDeletedOnes()
    {
        var page = Guid.CreateVersion7();
        var shown = CreateBoardItem(boardId: Guid.CreateVersion7());
        var onPrivateBoard = CreateBoardItem(boardId: Guid.CreateVersion7());
        var deleted = CreateBoardItem(boardId: shown.BoardId);
        deleted.Delete(TestUserId, TestNow);
        var otherPage = CreateBoardItem(boardId: shown.BoardId);
        SetupBoardItems(shown, onPrivateBoard, deleted, otherPage);
        SetupBoardItemLinks(
            PageLink(shown, page, TestNow.AddMinutes(1)), PageLink(onPrivateBoard, page, TestNow.AddMinutes(2)),
            PageLink(deleted, page, TestNow.AddMinutes(3)), PageLink(otherPage, Guid.CreateVersion7(), TestNow));
        VisibleBoards(shown.BoardId);

        var result = await Handler().Handle(new ListPageLinkedItemsQuery(page), CancellationToken.None);

        result.Data!.Items.Should().ContainSingle().Which.Should().Match<PageLinkedItemDto>(i => i.ItemId == shown.Id && i.BoardId == shown.BoardId);
        result.Data.HiddenCount.Should().Be(2);
    }

    [Fact]
    public async Task List_NoLinks_IsEmptyWithoutAskingForVisibility()
    {
        var result = await Handler().Handle(new ListPageLinkedItemsQuery(Guid.CreateVersion7()), CancellationToken.None);

        result.Data!.Items.Should().BeEmpty();
        result.Data.HiddenCount.Should().Be(0);
        _visibility.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task List_LinksOfAnotherWorkspace_AreNeverRead()
    {
        var page = Guid.CreateVersion7();
        var foreign = CreateBoardItem();
        SetupBoardItems(foreign);
        SetupBoardItemLinks(PageLink(foreign, page, TestNow, workspaceId: Guid.CreateVersion7()));
        VisibleBoards(foreign.BoardId);

        var result = await Handler().Handle(new ListPageLinkedItemsQuery(page), CancellationToken.None);

        result.Data!.Items.Should().BeEmpty();
        result.Data.HiddenCount.Should().Be(0);
    }

    [Fact]
    public void List_NeedsToSeeThePage()
    {
        var query = new ListPageLinkedItemsQuery(Guid.CreateVersion7());
        query.Action.Should().Be(Notrelix.Domain.Governance.Permissions.PermissionAction.ViewPage);
        query.Resource.Kind.Should().Be(PageKind);
        query.Resource.ResourceId.Should().Be(query.PageId);
    }
}
