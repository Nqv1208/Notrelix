using Notrelix.Application.Features.Governance.Public.Access;
using Notrelix.Domain.Accounts.Accounts;
using Notrelix.Domain.Documents.Pages;
using Notrelix.Domain.Governance.Permissions;
using Notrelix.Domain.Identity.Users;
using Notrelix.Domain.SharedKernel;
using Notrelix.Domain.WorkManagement.Boards;
using Notrelix.Domain.Workspaces.Workspaces;
using Notrelix.Infrastructure.Data.Authz;
using Notrelix.Integration.Tests.Containers;
using Notrelix.Testing.Application.Fakes;

namespace Notrelix.Integration.Tests.Governance;

/// <summary>
/// The Governance side of the guest invitation handshake: <see cref="GuestResourceAccessActionsAdapter"/> writes the
/// guest's view-only entry on the request's unit of work, only for a live resource of the invitation's own workspace.
/// </summary>
[Collection("Database")]
[Trait("Category", "Integration")]
public sealed class GuestResourceAccessActionsAdapterTests : IAsyncLifetime
{
    private readonly PostgresTestContainer _db;
    private Guid _accountId;
    private Guid _workspaceId;
    private Guid _otherWorkspaceId;
    private Guid _managerId;
    private Guid _boardId;
    private Guid _pageId;
    private Guid _otherBoardId;
    private Guid _archivedBoardId;
    private Guid _trashedPageId;

    public GuestResourceAccessActionsAdapterTests(PostgresTestContainer db) => _db = db;

    public async Task InitializeAsync()
    {
        await new DatabaseReset(_db.OwnerConnectionString).ResetAsync();
        var now = DateTimeOffset.UtcNow;
        var owner = User.Create($"adapter-{Guid.NewGuid():N}@example.com", "Adapter Owner", "hashed", now, true);
        owner.ConfirmEmail(owner.Id, now);
        var account = Account.Create("Adapter Co", $"adapter-{Guid.NewGuid():N}"[..20], AccountType.Team, owner.Id, now);
        var workspace = Workspace.Create(account.Id, owner.Id, "Adapter WS", $"adapter-ws-{Guid.NewGuid():N}"[..20], now);
        var other = Workspace.Create(account.Id, owner.Id, "Other WS", $"adapter-ot-{Guid.NewGuid():N}"[..20], now);
        var board = Board.Create(account.Id, workspace.Id, owner.Id, "Shared board", null, now);
        var archived = Board.Create(account.Id, workspace.Id, owner.Id, "Archived board", null, now);
        archived.Archive(owner.Id, now);
        var foreign = Board.Create(account.Id, other.Id, owner.Id, "Foreign board", null, now);
        var page = Page.Create(account.Id, workspace.Id, "Shared page", owner.Id, now);
        var trashed = Page.Create(account.Id, workspace.Id, "Trashed page", owner.Id, now);
        trashed.Delete(owner.Id, now);

        var system = new FakeCurrentTenantContext();
        system.SetSystem();
        await using var seed = _db.CreateOwnerContext(system);
        seed.Users.Add(owner);
        seed.Accounts.Add(account);
        seed.Workspaces.AddRange(workspace, other);
        seed.Boards.AddRange(board, archived, foreign);
        seed.Pages.AddRange(page, trashed);
        await seed.SaveChangesAsync();

        (_accountId, _workspaceId, _otherWorkspaceId, _managerId) = (account.Id, workspace.Id, other.Id, owner.Id);
        (_boardId, _pageId, _otherBoardId, _archivedBoardId, _trashedPageId) =
            (board.Id, page.Id, foreign.Id, archived.Id, trashed.Id);
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private GuestResourceEntryRequest Request(string kind, Guid resourceId, Guid guest, string level = "Viewer") =>
        new(_accountId, _workspaceId, kind, resourceId, guest, level, _managerId, DateTimeOffset.UtcNow);

    private async Task<GuestResourceEntryOutcome> EnsureAsync(GuestResourceEntryRequest request)
    {
        var system = new FakeCurrentTenantContext();
        system.SetSystem();
        await using var context = _db.CreateOwnerContext(system);
        var outcome = await new GuestResourceAccessActionsAdapter(context).EnsureGuestEntryAsync(request, default);
        // The adapter runs on the request's unit of work: it only stages the entry; the caller saves it.
        await context.SaveChangesAsync();
        return outcome;
    }

    private async Task<List<ResourcePermission>> EntriesOfAsync(Guid guest)
    {
        var system = new FakeCurrentTenantContext();
        system.SetSystem();
        await using var context = _db.CreateOwnerContext(system);
        return await context.ResourcePermissions.IgnoreQueryFilters().AsNoTracking()
            .Where(p => p.SubjectId == guest).ToListAsync();
    }

    [Theory]
    [InlineData("work-management.board")]
    [InlineData("documents.page")]
    public async Task AGuest_GetsOneViewOnlyEntry_OnALiveResourceOfTheWorkspace_AndAnInvitationHasNoSecondEntry(string kind)
    {
        var guest = Guid.CreateVersion7();
        var resourceId = kind == "documents.page" ? _pageId : _boardId;

        (await EnsureAsync(Request(kind, resourceId, guest))).Should().Be(GuestResourceEntryOutcome.Created);
        (await EnsureAsync(Request(kind, resourceId, guest))).Should().Be(GuestResourceEntryOutcome.Unchanged);

        var entries = await EntriesOfAsync(guest);
        entries.Should().ContainSingle();
        entries[0].Level.Should().Be(PermissionLevel.Viewer);
        entries[0].SubjectType.Should().Be(PermissionSubjectType.User);
        entries[0].ResourceKind.Value.Should().Be(kind);
        entries[0].WorkspaceId.Should().Be(_workspaceId);
    }

    [Theory]
    [InlineData("Editor")]
    [InlineData("Commenter")]
    public async Task AGuestEntry_IsViewOnly_WhateverLevelTheInvitationStored(string stored)
    {
        var guest = Guid.CreateVersion7();

        await EnsureAsync(Request("work-management.board", _boardId, guest, stored));

        (await EntriesOfAsync(guest)).Should().ContainSingle().Which.Level.Should().Be(PermissionLevel.Viewer);
    }

    [Theory]
    [InlineData("Manager")]
    [InlineData("Owner")]
    [InlineData("None")]
    [InlineData("nonsense")]
    public async Task ALevelAboveEditor_IsRefused_AndNothingIsWritten(string level)
    {
        var guest = Guid.CreateVersion7();

        var act = () => EnsureAsync(Request("work-management.board", _boardId, guest, level));

        await act.Should().ThrowAsync<ArgumentOutOfRangeException>();
        (await EntriesOfAsync(guest)).Should().BeEmpty();
    }

    [Fact]
    public async Task AHigherEntryTheGuestAlreadyHolds_IsNeverLowered_AndNeverDuplicated()
    {
        var guest = Guid.CreateVersion7();
        var system = new FakeCurrentTenantContext();
        system.SetSystem();
        await using (var seed = _db.CreateOwnerContext(system))
        {
            seed.ResourcePermissions.Add(ResourcePermission.Grant(
                _accountId, _workspaceId, ResourceKind.Create("work-management.board"), _boardId,
                PermissionSubjectType.User, guest, PermissionLevel.Editor, _managerId, DateTimeOffset.UtcNow));
            await seed.SaveChangesAsync();
        }

        (await EnsureAsync(Request("work-management.board", _boardId, guest))).Should().Be(GuestResourceEntryOutcome.Unchanged);

        (await EntriesOfAsync(guest)).Should().ContainSingle().Which.Level.Should().Be(PermissionLevel.Editor);
    }

    [Fact]
    public async Task ABoardOfAnotherWorkspace_AnArchivedBoard_ATrashedPage_AndAnUnknownKind_AreUnavailable_AndWriteNothing()
    {
        var guest = Guid.CreateVersion7();

        (await EnsureAsync(Request("work-management.board", _otherBoardId, guest)))
            .Should().Be(GuestResourceEntryOutcome.ResourceUnavailable, "the resource belongs to another workspace");
        (await EnsureAsync(Request("work-management.board", _archivedBoardId, guest)))
            .Should().Be(GuestResourceEntryOutcome.ResourceUnavailable);
        (await EnsureAsync(Request("documents.page", _trashedPageId, guest)))
            .Should().Be(GuestResourceEntryOutcome.ResourceUnavailable);
        (await EnsureAsync(Request("work-management.board", Guid.NewGuid(), guest)))
            .Should().Be(GuestResourceEntryOutcome.ResourceUnavailable);
        (await EnsureAsync(Request("chat.space", _boardId, guest)))
            .Should().Be(GuestResourceEntryOutcome.ResourceUnavailable);

        (await EntriesOfAsync(guest)).Should().BeEmpty();
        _otherWorkspaceId.Should().NotBe(_workspaceId);
    }
}
