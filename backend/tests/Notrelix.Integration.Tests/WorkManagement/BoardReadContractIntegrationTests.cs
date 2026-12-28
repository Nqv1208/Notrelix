using Notrelix.Application.Features.Governance.Public.Visibility;
using Notrelix.Application.Features.WorkManagement.BoardItems.Queries.GetBoardItem;
using Notrelix.Application.Features.WorkManagement.Boards.Queries.GetFullBoard;
using Notrelix.Application.Features.WorkManagement.Common.DTOs;
using Notrelix.Application.Features.WorkManagement.Ports.Collaboration;
using Notrelix.Domain.SharedKernel;
using Notrelix.Domain.SharedKernel.Ordering;
using Notrelix.Domain.WorkManagement.BoardGroups;
using Notrelix.Domain.WorkManagement.Boards;
using Notrelix.Domain.WorkManagement.Checklists;
using Notrelix.Domain.WorkManagement.Fields;
using Notrelix.Domain.WorkManagement.Items;
using Notrelix.Domain.WorkManagement.Labels;
using Notrelix.Domain.Workspaces.Workspaces;
using Notrelix.Integration.Tests.Containers;
using Notrelix.Testing.Application.Fakes;

namespace Notrelix.Integration.Tests.WorkManagement;

/// <summary>
/// The board read contract on PostgreSQL through the real query handlers: the full
/// board lists only non-archived root Items as group items, a parent's progress
/// counts its non-archived children and the done ones by status category, and the
/// item key, status and priority option ids and dates round-trip on both the
/// summary and the detail; field options carry their status category; the Space
/// id is shown only when the caller can see that Space.
/// </summary>
[Collection("Database")]
[Trait("Category", "Integration")]
public sealed class BoardReadContractIntegrationTests : IAsyncLifetime
{
    private static readonly DateTimeOffset Now = new(2026, 10, 12, 3, 40, 0, TimeSpan.Zero);

    private readonly PostgresTestContainer _db;
    private DatabaseReset _reset = null!;
    private Guid _accountId;
    private Guid _workspaceId;
    private Guid _userId;
    private Guid _spaceId;
    private Board _board = null!;
    private BoardGroup _group = null!;
    private BoardField _status = null!;
    private BoardField _priority = null!;
    private BoardItem _parent = null!;
    private BoardItem _doneChild = null!;
    private BoardItem _todoChild = null!;
    private BoardItem _archivedChild = null!;
    private BoardItem _archivedRoot = null!;
    private BoardItem _plain = null!;
    private BoardItem _trashed = null!;
    private Label _label = null!;

    public BoardReadContractIntegrationTests(PostgresTestContainer db)
    {
        _db = db;
    }

    public async Task InitializeAsync()
    {
        _reset = new DatabaseReset(_db.OwnerConnectionString);
        await _reset.ResetAsync();

        _accountId = Guid.NewGuid();
        _userId = Guid.NewGuid();
        _spaceId = Guid.NewGuid();
        var workspace = Workspace.Create(_accountId, _userId, "Read WS", $"read-{Guid.NewGuid():N}", Now);
        _workspaceId = workspace.Id;
        _board = Board.Create(_accountId, workspace.Id, _userId, "Read Board", null, Now, itemKeyPrefix: "WEB", spaceId: _spaceId);
        _group = BoardGroup.Create(_accountId, workspace.Id, _board.Id, "Group", Color.Create("#808080"), FractionalIndex.Create("a0"), _userId, Now);
        _status = BoardField.Create(_accountId, workspace.Id, _board.Id, "Status", FieldType.Status,
            FieldSettings.Create(JsonValue.Create("{\"transitions\":{}}")), FractionalIndex.Create("a1"), _userId, Now);
        _status.AddDefaultStatusOptions(_userId, Now);
        _priority = BoardField.Create(_accountId, workspace.Id, _board.Id, "Mức ưu tiên", FieldType.Select,
            FieldSettings.Empty(), FractionalIndex.Create("a2"), _userId, Now);
        _priority.AddOption("Cao", Color.Create("#E53935"), FractionalIndex.Create("a0"), _userId, Now);

        _parent = Root("Parent", "a0");
        _parent.SetTimeline(Now.AddDays(-1), Now.AddDays(6), _userId, Now);
        SetOption(_parent, _status, Category(WorkStatusCategory.InProgress));
        SetOption(_parent, _priority, _priority.Options.Single().Id);
        _doneChild = Child("Done child", "a1");
        SetOption(_doneChild, _status, Category(WorkStatusCategory.Done));
        _doneChild.Complete(Now, _userId, Now);
        _todoChild = Child("Todo child", "a2");
        SetOption(_todoChild, _status, Category(WorkStatusCategory.Todo));
        _archivedChild = Child("Archived child", "a3");
        SetOption(_archivedChild, _status, Category(WorkStatusCategory.Done));
        _archivedChild.Archive(_userId, Now);
        _archivedRoot = Root("Archived root", "a4");
        _archivedRoot.Archive(_userId, Now);
        _plain = Root("Plain", "a5");
        _trashed = Root("Trashed", "a6");
        _trashed.Delete(_userId, Now);

        _label = Label.Create(_accountId, workspace.Id, _board.Id, "Bug", LabelColor.Create("#E53935"), _userId, Now);

        await using var seed = _db.CreateOwnerContext(SystemTenant());
        seed.Workspaces.Add(workspace);
        seed.Boards.Add(_board);
        seed.BoardGroups.Add(_group);
        seed.BoardFields.AddRange(_status, _priority);
        seed.BoardItems.AddRange(_parent, _doneChild, _todoChild, _archivedChild, _archivedRoot, _plain, _trashed);
        seed.Labels.Add(_label);
        seed.BoardItemLabels.Add(BoardItemLabel.Create(_accountId, workspace.Id, _board.Id, _plain.Id, _label.Id, _userId, Now));
        // Both the parent (with sub-items) and the plain item (without) hold a checklist of 3 with 1 done.
        seed.Checklists.AddRange(ChecklistOf(_parent), ChecklistOf(_plain));
        // Plain is blocked by the open Parent and by the completed child: only the open one counts.
        var itemKind = ResourceKind.Create("work-management.board-item");
        seed.BoardItemLinks.AddRange(
            BoardItemLink.Create(_accountId, workspace.Id, _board.Id, _plain.Id, ResourceRef.Create(itemKind, _parent.Id, workspace.Id), BoardItemLinkType.Dependency, _userId, Now),
            BoardItemLink.Create(_accountId, workspace.Id, _board.Id, _plain.Id, ResourceRef.Create(itemKind, _doneChild.Id, workspace.Id), BoardItemLinkType.Dependency, _userId, Now));
        await seed.SaveChangesAsync();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task FullBoard_ListsOnlyNonArchivedRootItems_WithTheirValuesAndChildProgress()
    {
        var board = await FullBoardAsync(visibleSpaces: [_spaceId]);

        board.SpaceId.Should().Be(_spaceId);
        board.ItemKeyPrefix.Should().Be("WEB");
        var items = board.Lists.Single(l => l.Id == _group.Id).BoardItems;
        items.Select(i => i.Name).Should().Equal(["Parent", "Plain"], "archived Items and child Items are not group items");

        var parent = items.Single(i => i.Id == _parent.Id);
        parent.ItemKey.Should().Be("WEB-1");
        parent.ParentItemId.Should().BeNull();
        parent.StatusOptionId.Should().Be(Category(WorkStatusCategory.InProgress));
        parent.PriorityOptionId.Should().Be(_priority.Options.Single().Id);
        parent.DueAt.Should().Be(Now.AddDays(6));
        parent.StartedAt.Should().Be(Now.AddDays(-1));
        parent.CompletedAt.Should().BeNull();
        parent.ChildProgress.Should().Be(new BoardItemChildProgressDto(1, 2), "two non-archived children, one in the done category");
        parent.Version.Should().Be(_parent.Version);

        var plain = items.Single(i => i.Id == _plain.Id);
        plain.ItemKey.Should().Be("WEB-6");
        plain.StatusOptionId.Should().BeNull();
        plain.PriorityOptionId.Should().BeNull();
        plain.ChildProgress.Should().BeNull("an Item without child Items has no derived progress");
        plain.OpenBlockerCount.Should().Be(1, "only the not-completed blocker counts");
        parent.OpenBlockerCount.Should().Be(0);
    }

    [Fact]
    public async Task Progress_IsTheSubItemShare_AndAChecklistKeepsItsOwnCount()
    {
        var board = await FullBoardAsync(visibleSpaces: [_spaceId]);
        var items = board.Lists.Single(l => l.Id == _group.Id).BoardItems;

        // One precedence: with sub-items the progress is theirs (1 of 2), whatever the checklist holds.
        var parent = items.Single(i => i.Id == _parent.Id);
        parent.ChildProgress.Should().Be(new BoardItemChildProgressDto(1, 2));
        (parent.ChecklistProgress, parent.ChecklistTotal).Should().Be((1, 3), "the checklist is its own count and never feeds the parent's progress");

        // Without sub-items there is no derived progress: a checklist does not become one.
        var plain = items.Single(i => i.Id == _plain.Id);
        plain.ChildProgress.Should().BeNull();
        (plain.ChecklistProgress, plain.ChecklistTotal).Should().Be((1, 3));

        // The detail read agrees with the board read.
        (await ItemAsync(_parent.Id)).ChildProgress.Should().Be(parent.ChildProgress);
    }

    [Fact]
    public async Task FullBoard_FieldOptionsCarryTheirStatusCategory()
    {
        var board = await FullBoardAsync(visibleSpaces: [_spaceId]);

        var status = board.Columns.Single(c => c.Id == _status.Id);
        status.Options!.OrderBy(o => o.Position, StringComparer.Ordinal).Select(o => (o.Name, o.Category)).Should().Equal(
            ("Cần làm", "todo"), ("Đang làm", "in_progress"), ("Chờ duyệt", "review"), ("Hoàn thành", "done"));
        var priority = board.Columns.Single(c => c.Id == _priority.Id);
        priority.Options!.Should().ContainSingle().Which.Should().BeEquivalentTo(
            new { Id = _priority.Options.Single().Id, Name = "Cao", Color = "#E53935", Category = (string?)null });
    }

    [Fact]
    public async Task FullBoard_CountsTheLiveItemsHoldingAValueOfEachField()
    {
        var board = await FullBoardAsync(visibleSpaces: [_spaceId]);

        // The parent and its two live children; the archived child does not count.
        board.Columns.Single(c => c.Id == _status.Id).ValueCount.Should().Be(3);
        board.Columns.Single(c => c.Id == _priority.Id).ValueCount.Should().Be(1);
    }

    [Fact]
    public async Task BoardList_CarriesTheKeyPrefixAndTheNameOfAVisibleSpace()
    {
        var visibility = new Mock<IResourceVisibility>();
        visibility.Setup(v => v.VisibleBoardIdsAsync(_workspaceId, _userId, It.IsAny<CancellationToken>())).ReturnsAsync([_board.Id]);
        visibility.Setup(v => v.VisibleSpaceIdsAsync(_workspaceId, _userId, It.IsAny<CancellationToken>())).ReturnsAsync([_spaceId]);
        visibility.Setup(v => v.SpaceNamesAsync(_workspaceId, It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, string> { [_spaceId] = "Khối Công nghệ" });
        await using var context = _db.CreateOwnerContext(Tenant());

        var result = await new Notrelix.Application.Features.WorkManagement.Boards.Queries.GetBoards.GetBoardsQueryHandler(context, visibility.Object, Request())
            .Handle(new Notrelix.Application.Features.WorkManagement.Boards.Queries.GetBoards.GetBoardsQuery(_workspaceId), CancellationToken.None);

        var listed = result.Data!.Single();
        listed.ItemKeyPrefix.Should().Be("WEB");
        listed.DepartmentName.Should().Be("Khối Công nghệ");
    }

    [Fact]
    public async Task FullBoard_HidesASpaceTheCallerCannotSee()
    {
        var board = await FullBoardAsync(visibleSpaces: []);

        board.SpaceId.Should().BeNull("a Space the caller cannot see is never disclosed");
    }

    [Fact]
    public async Task ItemDetail_CarriesTheSameValues_ForAParentAndAChild()
    {
        var parent = await ItemAsync(_parent.Id);
        parent.ItemKey.Should().Be("WEB-1");
        parent.StatusOptionId.Should().Be(Category(WorkStatusCategory.InProgress));
        parent.PriorityOptionId.Should().Be(_priority.Options.Single().Id);
        parent.DueAt.Should().Be(Now.AddDays(6));
        parent.ChildProgress.Should().Be(new BoardItemChildProgressDto(1, 2));

        var child = await ItemAsync(_doneChild.Id);
        child.ItemKey.Should().Be("WEB-2");
        child.ParentItemId.Should().Be(_parent.Id);
        child.StatusOptionId.Should().Be(Category(WorkStatusCategory.Done));
        child.CompletedAt.Should().Be(Now);
        child.ChildProgress.Should().BeNull();
    }

    [Fact]
    public async Task ItemDetail_ForADeletedItem_AnswersNotFoundWithTheDeleterName()
    {
        var act = () => ItemAsync(_trashed.Id, guest: false);

        var missing = (await act.Should().ThrowAsync<NotFoundException>()).Which;
        missing.ErrorCode.Should().Be(GetBoardItemQueryHandler.DeletedCode);
        missing.Extensions["deletedByName"].Should().Be("Ada Lovelace");
    }

    [Fact]
    public async Task ItemDetail_ForADeletedItem_NamesNoOneToAGuest()
    {
        var act = () => ItemAsync(_trashed.Id, guest: true);

        var missing = (await act.Should().ThrowAsync<NotFoundException>()).Which;
        missing.ErrorCode.Should().Be(GetBoardItemQueryHandler.DeletedCode);
        missing.Extensions["deletedByName"].Should().BeNull();
    }

    [Fact]
    public async Task ItemDetail_ForAnIdThatNeverExisted_StaysThePlainNotFound()
    {
        var act = () => ItemAsync(Guid.NewGuid(), guest: false);

        var missing = (await act.Should().ThrowAsync<NotFoundException>()).Which;
        missing.ErrorCode.Should().BeNull();
        missing.Extensions.Should().BeEmpty();
    }

    [Fact]
    public async Task ItemDetail_ForAnArchivedItem_NamesTheArchiverToAMemberButNotToAGuest()
    {
        (await ItemAsync(_archivedRoot.Id, guest: false)).ArchivedByName.Should().Be("Ada Lovelace");
        (await ItemAsync(_archivedRoot.Id, guest: true)).ArchivedByName.Should().BeNull();
    }

    [Fact]
    public async Task ItemDetail_ForACompletedItem_NamesTheCompleterAndTheLastEditorToAMember()
    {
        var detail = await ItemAsync(_doneChild.Id, guest: false);

        detail.CompletedByName.Should().Be("Ada Lovelace");
        detail.UpdatedByName.Should().Be("Ada Lovelace");
    }

    [Fact]
    public async Task ItemDetail_ForACompletedItem_NamesNeitherTheCompleterNorTheLastEditorToAGuest()
    {
        var detail = await ItemAsync(_doneChild.Id, guest: true);

        detail.CompletedBy.Should().Be(_userId, "the id stays, only the name is withheld");
        detail.CompletedByName.Should().BeNull();
        detail.UpdatedByName.Should().BeNull();
    }

    [Fact]
    public async Task FullBoard_PagedWithSearch_KeepsTheItemsWhoseTitleOrKeyHoldsTheText_IgnoringCase()
    {
        var byTitle = await FullBoardAsync([_spaceId], search: "PLAIN");
        byTitle.Lists.Single(l => l.Id == _group.Id).BoardItems.Select(i => i.Name).Should().Equal(["Plain"]);
        byTitle.Lanes!.Sum(l => l.FilteredCount).Should().Be(1);
        byTitle.Lanes!.Sum(l => l.ItemCount).Should().Be(2, "the search narrows the filtered size, not the lane's own");

        var byKey = await FullBoardAsync([_spaceId], search: _parent.ItemKey!.ToLowerInvariant());
        byKey.Lists.Single(l => l.Id == _group.Id).BoardItems.Select(i => i.Name).Should().Equal(["Parent"]);
    }

    [Fact]
    public async Task FullBoard_PagedWithALabelFilter_KeepsOnlyTheItemsHoldingAnyOfTheLabels_AndALabelOfNoItemMatchesNothing()
    {
        var any = await FullBoardAsync([_spaceId], filter: $"c2:and~%24label.has_any.{_label.Id}");
        any.Lists.Single(l => l.Id == _group.Id).BoardItems.Select(i => i.Name).Should().Equal(["Plain"]);
        any.Lanes!.Sum(l => l.FilteredCount).Should().Be(1);
        any.Lanes!.Sum(l => l.ItemCount).Should().Be(2, "the filter narrows the filtered size, not the lane's own");

        var other = await FullBoardAsync([_spaceId], filter: $"c2:and~%24label.has_any.{Guid.NewGuid()}");
        other.Lists.Single(l => l.Id == _group.Id).BoardItems.Should().BeEmpty("a label of another board matches nothing");
        other.Lanes!.Sum(l => l.FilteredCount).Should().Be(0);
    }

    private async Task<FullBoardDto> FullBoardAsync(IReadOnlyList<Guid> visibleSpaces, string? search = null, string? filter = null)
    {
        var visibility = new Mock<IResourceVisibility>();
        visibility.Setup(v => v.VisibleSpaceIdsAsync(_workspaceId, _userId, It.IsAny<CancellationToken>())).ReturnsAsync(visibleSpaces);
        await using var context = _db.CreateOwnerContext(Tenant());
        var result = await new GetFullBoardQueryHandler(context, Actors(), new Notrelix.Application.Features.WorkManagement.BoardItems.Services.BoardItemSummaryBuilder(context, Actors(), Collaboration(), Request()), new Notrelix.Infrastructure.Data.WorkManagement.PostgresBoardItemPageReader(context, new Notrelix.Application.Features.Workspaces.Settings.Services.WorkspaceTimeZoneFacts(context)), visibility.Object, Request())
            .Handle(search is null && filter is null ? new GetFullBoardQuery(_board.Id) : new GetFullBoardQuery(_board.Id, 50, Filter: filter, Search: search), CancellationToken.None);
        result.Succeeded.Should().BeTrue();
        return result.Data!;
    }

    private async Task<BoardItemDto> ItemAsync(Guid itemId, bool guest = false)
    {
        await using var context = _db.CreateOwnerContext(Tenant());
        var actors = new Mock<IActorLookupService>();
        actors.Setup(a => a.FindManyAsync(It.IsAny<IReadOnlyList<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyList<Guid> ids, CancellationToken _) =>
                (IReadOnlyList<ActorSnapshot>)ids.Select(id => new ActorSnapshot(id, "Ada Lovelace", null)).ToList());
        var access = new Mock<IWorkspaceAccessResolver>();
        access.Setup(a => a.ResolveAsync(_workspaceId, _userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new WorkspaceAccessSnapshot(_accountId, _workspaceId, _userId, true, true, IsGuest: guest));
        var result = await new GetBoardItemQueryHandler(context, actors.Object, Collaboration(), Request(), access.Object)
            .Handle(new GetBoardItemQuery(itemId), CancellationToken.None);
        result.Succeeded.Should().BeTrue();
        return result.Data!;
    }

    private Checklist ChecklistOf(BoardItem item)
    {
        var checklist = Checklist.Create(_accountId, _workspaceId, item.Id, "Steps", FractionalIndex.Create("a0"), _userId, Now);
        var first = checklist.AddItem("One", FractionalIndex.Create("a0"), _userId, Now);
        checklist.AddItem("Two", FractionalIndex.Create("a1"), _userId, Now);
        checklist.AddItem("Three", FractionalIndex.Create("a2"), _userId, Now);
        checklist.SetItemCompletion(first.Id, true, _userId, Now);
        return checklist;
    }

    private Guid Category(WorkStatusCategory category) => _status.Options.Single(o => o.Category == category).Id;

    private BoardItem Root(string name, string position)
    {
        var (sequence, key) = _board.GenerateNextItemIdentity(_userId, Now);
        return BoardItem.CreateRoot(_accountId, _workspaceId, _board.Id, _group.Id, name, FractionalIndex.Create(position), _userId, Now, key, sequence);
    }

    private BoardItem Child(string name, string position)
    {
        var (sequence, key) = _board.GenerateNextItemIdentity(_userId, Now);
        var path = ItemParentPath.Create(_accountId, _workspaceId, _board.Id, _parent.Id, 0, []);
        return BoardItem.CreateChild(path, _group.Id, name, FractionalIndex.Create(position), _userId, Now, key, sequence);
    }

    private void SetOption(BoardItem item, BoardField field, Guid optionId) =>
        item.UpdateFieldValue(field, FieldValue.Create(JsonValue.Create($"\"{optionId}\"")), _userId, Now);

    private static IActorLookupService Actors()
    {
        var actors = new Mock<IActorLookupService>();
        actors.Setup(a => a.FindManyAsync(It.IsAny<IReadOnlyList<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Array.Empty<ActorSnapshot>());
        return actors.Object;
    }

    private static IWorkManagementCollaborationReadPort Collaboration()
    {
        var port = new Mock<IWorkManagementCollaborationReadPort>();
        port.Setup(p => p.GetCountsAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyCollection<Guid> ids, CancellationToken _) =>
                (IReadOnlyDictionary<Guid, WorkItemCollaborationCounts>)ids.ToDictionary(id => id, _ => new WorkItemCollaborationCounts(0, 0)));
        return port.Object;
    }

    private FakeCurrentRequestContext Request()
    {
        var request = new FakeCurrentRequestContext().AsUser(_userId);
        request.Tenant.SetWorkspace(_accountId, _workspaceId, _userId);
        return request;
    }

    private ICurrentTenantContext Tenant()
    {
        var tenant = new FakeCurrentTenantContext();
        tenant.SetWorkspace(_accountId, _workspaceId, _userId);
        return tenant;
    }

    private static ICurrentTenantContext SystemTenant()
    {
        var tenant = new FakeCurrentTenantContext();
        tenant.SetSystem();
        return tenant;
    }
}
