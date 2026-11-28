using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Notrelix.Application.EventMappers.Documents;
using Notrelix.Application.Features.Documents.Blocks.Commands.CreateBlock;
using Notrelix.Application.Features.Documents.Blocks.Commands.ReorderBlocks;
using Notrelix.Application.Features.Documents.Blocks.Commands.UpdateBlock;
using Notrelix.Domain.Documents.Pages;
using Notrelix.Domain.Workspaces.Workspaces;
using Notrelix.Infrastructure.Data;
using Notrelix.Infrastructure.Data.Interceptors;
using Notrelix.Infrastructure.Data.Messaging;
using Notrelix.Infrastructure.Documents.Blocks;
using Notrelix.Infrastructure.Events;
using Notrelix.Infrastructure.Messaging;
using Notrelix.Integration.Tests.Containers;
using Notrelix.Testing.Application.Fakes;

namespace Notrelix.Integration.Tests.Documents;

/// <summary>
/// UC-DCT-J01 on the real stack: each block save that changes something (create, edit, reorder) stages exactly one
/// <c>page.blocks-saved</c> through the outbox with its transaction, and a save that changes nothing stages none.
/// Real handlers, the Postgres page lock, one request per transaction.
/// </summary>
[Collection("Database")]
[Trait("Category", "Integration")]
public sealed class PageBlocksSavedOutboxIntegrationTests : IAsyncLifetime
{
    private static readonly DateTimeOffset T0 = DateTimeOffset.UtcNow;
    private readonly PostgresTestContainer _db;
    private Guid _accountId;
    private Guid _workspaceId;
    private Guid _userId;
    private Guid _pageId;

    public PageBlocksSavedOutboxIntegrationTests(PostgresTestContainer db) => _db = db;

    public async Task InitializeAsync()
    {
        await new DatabaseReset(_db.OwnerConnectionString).ResetAsync();
        _accountId = Guid.NewGuid();
        _userId = Guid.NewGuid();
        var workspace = Workspace.Create(_accountId, _userId, "Blocks WS", $"blk-{Guid.NewGuid():N}", T0);
        var page = Page.Create(_accountId, workspace.Id, "Plan", _userId, T0);
        (_workspaceId, _pageId) = (workspace.Id, page.Id);
        await using var seed = _db.CreateOwnerContext(SystemTenant());
        seed.Workspaces.Add(workspace);
        seed.Pages.Add(page);
        await seed.SaveChangesAsync();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private static FakeCurrentTenantContext SystemTenant()
    {
        var tenant = new FakeCurrentTenantContext();
        tenant.SetSystem();
        return tenant;
    }

    private sealed class FixedClock(DateTimeOffset now) : IDateTimeProvider
    {
        public DateTimeOffset UtcNow => now;
    }

    private static DomainEventInterceptor Outbox()
    {
        var services = new ServiceCollection();
        services.AddSingleton<IIntegrationEventMapper>(new PageEventMapper());
        return new DomainEventInterceptor(
            new FixedClock(T0),
            new EventTypeRegistry(),
            ClassificationPolicy.CreateBuilder().Build(),
            DeliveryPolicy.CreateBuilder().Build(),
            new CompositeIntegrationEventMapper(services.BuildServiceProvider()),
            new IntegrationEventCollector());
    }

    private async Task<T> InRequestAsync<T>(Func<ApplicationDbContext, FakeCurrentRequestContext, Task<T>> work)
    {
        var request = new FakeCurrentRequestContext().AsUser(_userId);
        request.Tenant.SetWorkspace(_accountId, _workspaceId, _userId);
        await using var context = _db.CreateOwnerContext(SystemTenant(), Outbox());
        await using var transaction = await context.Database.BeginTransactionAsync();
        var result = await work(context, request);
        await context.SaveChangesAsync();
        await transaction.CommitAsync();
        return result;
    }

    private async Task<int> StagedAsync()
    {
        await using var probe = _db.CreateOwnerContext(SystemTenant());
        return await probe.Set<MessagingOutboxMessage>().IgnoreQueryFilters()
            .CountAsync(m => m.WorkspaceId == _workspaceId && m.MessageName == "page.blocks-saved");
    }

    private static JsonElement Text(string text) =>
        JsonDocument.Parse($"{{\"v\":1,\"runs\":[{{\"text\":\"{text}\",\"marks\":[]}}]}}").RootElement;

    [Fact]
    public async Task EachChangingSave_StagesOnePageBlocksSaved_AndANoOpSave_StagesNone()
    {
        var clock = new FixedClock(T0);
        CreateBlockCommandHandler Create(ApplicationDbContext c, FakeCurrentRequestContext r) => new(c, new PostgresPageBlockWriteLock(c), r, clock);

        var first = await InRequestAsync((c, r) => Create(c, r).Handle(new CreateBlockCommand(_pageId, null, "paragraph", Text("one"), null, null, null), default));
        first.Succeeded.Should().BeTrue(string.Join("; ", first.Errors));
        (await StagedAsync()).Should().Be(1, "creating a block is a change");

        var second = await InRequestAsync((c, r) => Create(c, r).Handle(new CreateBlockCommand(_pageId, null, "paragraph", Text("two"), null, first.Data.Id, null), default));
        (await StagedAsync()).Should().Be(2);

        var edited = await InRequestAsync((c, r) => new UpdateBlockCommandHandler(c, new FakeCurrentUser { UserId = _userId }, clock)
            .Handle(new UpdateBlockCommand(_pageId, first.Data.Id, null, Text("one, edited"), null, first.Data.Version), default));
        edited.Succeeded.Should().BeTrue(string.Join("; ", edited.Errors));
        (await StagedAsync()).Should().Be(3, "an edit is a change");

        var same = await InRequestAsync((c, r) => new UpdateBlockCommandHandler(c, new FakeCurrentUser { UserId = _userId }, clock)
            .Handle(new UpdateBlockCommand(_pageId, first.Data.Id, null, Text("one, edited"), null, edited.Data.Version), default));
        same.Succeeded.Should().BeTrue(string.Join("; ", same.Errors));
        (await StagedAsync()).Should().Be(3, "saving the same text changes nothing and announces nothing");

        // Move the second block before the first: a reorder is a block save too.
        var reordered = await InRequestAsync((c, r) => new ReorderBlocksCommandHandler(c, new PostgresPageBlockWriteLock(c), r, clock)
            .Handle(new ReorderBlocksCommand(_pageId, [new ReorderBlockItem(second.Data.Id, second.Data.Version, null, null, first.Data.Id, null)]), default));
        reordered.Succeeded.Should().BeTrue(string.Join("; ", reordered.Errors));
        (await StagedAsync()).Should().Be(4, "a reorder that moves a block announces one save");
    }
}
