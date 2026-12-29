using Notrelix.Application.Features.WorkManagement.BoardItems.Services;
using Notrelix.Domain.SharedKernel;
using Notrelix.Domain.SharedKernel.Ordering;
using Notrelix.Domain.WorkManagement.BoardGroups;
using Notrelix.Domain.WorkManagement.Items;
using Notrelix.Application.Features.Workspaces.Settings.Services;
using Notrelix.Domain.Workspaces.Workspaces;
using Notrelix.Integration.Tests.Containers;
using Notrelix.Testing.Application.Fakes;

namespace Notrelix.Integration.Tests.Rls;

/// <summary>
/// A calendar change applied to an item on the background login under the workspace tenant of the message: the item of that
/// workspace takes the provider's title and date; the same item id named by a fact of another workspace is not touched.
/// </summary>
[Collection("DatabaseAppRole")]
[Trait("Category", "RlsAppRole")]
public sealed class CalendarChangeAppliedRealRoleTests : IAsyncLifetime
{
    private static readonly DateTimeOffset Now = new(2026, 12, 13, 9, 0, 0, TimeSpan.Zero);

    private readonly AppRoleTestContainer _fixture;
    private AppRoleTenant _a = null!;
    private AppRoleTenant _b = null!;
    private Guid _itemId;

    public CalendarChangeAppliedRealRoleTests(AppRoleTestContainer fixture) => _fixture = fixture;

    public async Task InitializeAsync()
    {
        await _fixture.ResetAsync();
        _a = await AppRoleTenants.SeedAsync(_fixture, "a-calendar-apply@example.com", "Aaa", "hash");
        _b = await AppRoleTenants.SeedAsync(_fixture, "b-calendar-apply@example.com", "Bbb", "hash");

        var group = BoardGroup.Create(_a.AccountId, _a.WorkspaceId, _a.BoardId, "Todo", Color.Create("#808080"), FractionalIndex.Create("a0"), _a.User.Id, Now);
        var item = BoardItem.CreateRoot(_a.AccountId, _a.WorkspaceId, _a.BoardId, group.Id, "Ship it", FractionalIndex.Create("a0"), _a.User.Id, Now);
        var system = new FakeCurrentTenantContext();
        system.SetSystem();
        await using var owner = _fixture.CreateOwnerContext(system);
        owner.BoardGroups.Add(group);
        owner.BoardItems.Add(item);
        // Not the default zone, so the assertion below shows the zone was read on this login.
        var workspace = await owner.Workspaces.SingleAsync(w => w.Id == _a.WorkspaceId);
        workspace.UpdateSettings(WorkspaceSettings.Create(timeZone: "Asia/Tokyo"), _a.User.Id, DateTimeOffset.UtcNow.AddDays(1));
        await owner.SaveChangesAsync();
        _itemId = item.Id;
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private async Task<CalendarChangeOutcome> ApplyAsync(AppRoleTenant tenantOfTheMessage, Guid workspaceNamedByFact)
    {
        var tenant = new FakeCurrentTenantContext();
        tenant.SetWorkspace(tenantOfTheMessage.AccountId, tenantOfTheMessage.WorkspaceId, userId: null);
        await using var worker = _fixture.CreateWorkerContext(tenant);
        await using var transaction = await worker.Database.BeginTransactionAsync();
        var rls = new Notrelix.Infrastructure.Data.Rls.RlsSessionContext(
            worker, Microsoft.Extensions.Options.Options.Create(new Notrelix.Application.Common.Data.Rls.RlsOptions { Enabled = true, SetSessionContext = true }), tenant);
        await rls.ApplyAsync(CancellationToken.None);
        var outcome = await new ApplyCalendarChangeUseCase(worker, FakeDateTimeProvider.WithFixedTime(Now), new WorkspaceTimeZoneFacts(worker))
            .ApplyAsync(workspaceNamedByFact, _itemId, "Ship it on Friday", new DateTime(2026, 12, 18), _a.User.Id, CancellationToken.None);
        await worker.SaveChangesAsync();
        await transaction.CommitAsync();
        return outcome;
    }

    private async Task<BoardItem> ReadAsync()
    {
        var system = new FakeCurrentTenantContext();
        system.SetSystem();
        await using var owner = _fixture.CreateOwnerContext(system);
        return await owner.BoardItems.AsNoTracking().SingleAsync(i => i.Id == _itemId);
    }

    [Fact]
    public async Task TheItemOfTheMessagesWorkspace_TakesTheProviderTitleAndDate()
    {
        (await ApplyAsync(_a, _a.WorkspaceId)).Should().Be(CalendarChangeOutcome.Applied);

        var item = await ReadAsync();
        item.Name.Should().Be("Ship it on Friday");
        item.DueAt.Should().Be(new DateTimeOffset(2026, 12, 18, 8, 0, 0, TimeSpan.Zero), "17:00 in the workspace's zone");
        item.UpdatedBy.Should().Be(_a.User.Id);
    }

    [Fact]
    public async Task AFactOfAnotherWorkspace_DoesNotTouchTheItem()
    {
        (await ApplyAsync(_b, _b.WorkspaceId)).Should().Be(CalendarChangeOutcome.Skipped);
        (await ApplyAsync(_b, _a.WorkspaceId)).Should().Be(CalendarChangeOutcome.Skipped, "the tenant of the message does not reach a workspace it is not in");

        (await ReadAsync()).Name.Should().Be("Ship it");
    }
}
