using Microsoft.Extensions.DependencyInjection;
using Notrelix.Application.Features.Collaboration.Activity;
using Notrelix.Application.Features.Collaboration.Activity.Queries.GetPageActivity;
using Notrelix.Application.Features.Collaboration.Activity.Queries.GetResourceActivity;
using Notrelix.Domain.Governance.Permissions;
using Notrelix.Domain.WorkManagement.Boards;
using Notrelix.Domain.Workspaces.Members;
using Notrelix.Infrastructure.Data.Projections.Activity;
using Notrelix.Integration.Tests.Containers;
using Notrelix.Integration.Tests.Workspaces.OrgTree;
using AppForbidden = Notrelix.Application.Common.Exceptions.ForbiddenException;
using AppNotFound = Notrelix.Application.Common.Exceptions.NotFoundException;

namespace Notrelix.Integration.Tests.Collaboration;

/// <summary>
/// An Item's and a Page's history on PostgreSQL through the real pipeline (policy engine, resource locator, RLS): a member who
/// can view the target reads it newest first with the actor resolved and pages by number, an unknown page is an empty list, and a
/// person who cannot view the target, an outsider and another tenant all get NotFound, as for a made-up id.
/// </summary>
[Collection("Database")]
[Trait("Category", "Integration")]
public sealed class ResourceActivityReadIntegrationTests : IAsyncLifetime
{
    private readonly PostgresTestContainer _db;
    private readonly OrgTreeTestHost _host;

    public ResourceActivityReadIntegrationTests(PostgresTestContainer db)
    {
        _db = db;
        _host = new OrgTreeTestHost(db);
    }

    public async Task InitializeAsync() => await new DatabaseReset(_db.OwnerConnectionString).ResetAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    private ServiceProvider Provider(Guid accountId, Guid userId) =>
        _host.CreateProvider(accountId, userId, services =>
            services.AddScoped<Notrelix.Application.Features.Collaboration.Activity.Ports.IResourceActivityReader, Notrelix.Infrastructure.Data.Collaboration.ResourceActivityReader>());

    private Task SeedRowsAsync(OrgStack stack, string kind, string subjectType, Guid resourceId, params (string Type, int MinutesAgo)[] rows) =>
        _host.WithSystemContextAsync(seed =>
        {
            foreach (var (type, minutesAgo) in rows)
            {
                seed.WorkspaceActivityLogs.Add(WorkspaceActivityLogRecord.Create(
                    stack.WorkspaceId, "work", type, subjectType, resourceId, OrgTreeTestHost.BaseTime.AddMinutes(-minutesAgo),
                    sourceEventId: Guid.CreateVersion7(), actorUserId: stack.OwnerId, resourceType: kind, resourceId: resourceId, title: type));
            }

            return Task.CompletedTask;
        });

    [Fact]
    public async Task AMemberReadsAnItemsHistory_NewestFirst_ByPage_AndAnUnknownPageIsEmpty()
    {
        var stack = await _host.SeedWorkspaceAsync();
        var member = await _host.AddMemberAsync(stack, WorkspaceRole.Member, "Member");
        var board = await _host.SeedBoardAsync(stack, "Roadmap");
        var item = await _host.SeedAssignedItemAsync(stack, board, member, "Ship it");
        await SeedRowsAsync(stack, ItemActivityTypes.ResourceKind, ItemActivityTypes.SubjectType, item,
            (ItemActivityTypes.Created, 30), (ItemActivityTypes.Renamed, 20), (ItemActivityTypes.FieldChanged, 10));

        using var provider = Provider(stack.AccountId, member);
        var first = await OrgTreeTestHost.QueryAsync(provider, GetResourceActivityQuery.ForBoardItem(item, 1, 2));
        first.Total.Should().Be(3);
        first.Data.Select(d => d.Type).Should().Equal(ItemActivityTypes.FieldChanged, ItemActivityTypes.Renamed);
        first.Data.Should().OnlyContain(d => d.ActorName != null, "the actor is resolved at read time");

        (await OrgTreeTestHost.QueryAsync(provider, GetResourceActivityQuery.ForBoardItem(item, 2, 2)))
            .Data.Select(d => d.Type).Should().Equal(ItemActivityTypes.Created);
        (await OrgTreeTestHost.QueryAsync(provider, GetResourceActivityQuery.ForBoardItem(item, 9, 2)))
            .Data.Should().BeEmpty("an unknown page is an empty list, not an error");
    }

    [Fact]
    public async Task AnItemsHistory_IsNotFound_ForAMemberWithoutTheBoard_AnOutsiderAndAnotherTenant()
    {
        var stack = await _host.SeedWorkspaceAsync();
        var member = await _host.AddMemberAsync(stack, WorkspaceRole.Member, "Member");
        var outsider = await _host.AddOutsiderAsync(stack);
        var other = await _host.SeedWorkspaceAsync();
        var secret = await _host.SeedBoardAsync(stack, "Secret", BoardVisibility.Private);
        var item = await _host.SeedAssignedItemAsync(stack, secret, stack.OwnerId, "Hidden");
        await SeedRowsAsync(stack, ItemActivityTypes.ResourceKind, ItemActivityTypes.SubjectType, item, (ItemActivityTypes.Created, 5));

        using (var asOwner = Provider(stack.AccountId, stack.OwnerId))
            (await OrgTreeTestHost.QueryAsync(asOwner, GetResourceActivityQuery.ForBoardItem(item))).Total.Should().Be(1);

        foreach (var (account, user) in new[] { (stack.AccountId, member), (stack.AccountId, outsider), (other.AccountId, other.OwnerId) })
        {
            using var provider = Provider(account, user);
            var read = () => OrgTreeTestHost.QueryAsync(provider, GetResourceActivityQuery.ForBoardItem(item));
            await read.Should().ThrowAsync<AppNotFound>();
        }

        using var stranger = Provider(stack.AccountId, member);
        var madeUp = () => OrgTreeTestHost.QueryAsync(stranger, GetResourceActivityQuery.ForBoardItem(Guid.NewGuid()));
        await madeUp.Should().ThrowAsync<AppNotFound>("the same answer as for the hidden Item");
    }

    [Fact]
    public async Task APagesActivity_IsReadByAViewer_ForbiddenToADeniedMember_AndNotFoundForAnOutsiderAndAnotherTenant()
    {
        var stack = await _host.SeedWorkspaceAsync();
        var member = await _host.AddMemberAsync(stack, WorkspaceRole.Member, "Member");
        var denied = await _host.AddMemberAsync(stack, WorkspaceRole.Member, "Denied");
        var outsider = await _host.AddOutsiderAsync(stack);
        var other = await _host.SeedWorkspaceAsync();
        var page = await _host.SeedPageAsync(stack, "Spec");
        await _host.SeedRuleAsync(stack, PermissionSubjectType.User, denied, PermissionAction.ViewPage, PermissionEffect.Deny, "documents.page", page);
        await SeedRowsAsync(stack, PageActivityTypes.ResourceKind, PageActivityTypes.SubjectType, page,
            (PageActivityTypes.Created, 20), (PageActivityTypes.Renamed, 10));

        using (var asMember = Provider(stack.AccountId, member))
        {
            var read = await OrgTreeTestHost.QueryAsync(asMember, new GetPageActivityQuery(page));
            read.Data.Select(d => d.Type).Should().Equal(PageActivityTypes.Renamed, PageActivityTypes.Created);
        }

        using (var asDenied = Provider(stack.AccountId, denied))
        {
            var read = () => OrgTreeTestHost.QueryAsync(asDenied, new GetPageActivityQuery(page));
            await read.Should().ThrowAsync<AppForbidden>("a member the page is denied to gets the permission-denied answer");
        }

        foreach (var (account, user) in new[] { (stack.AccountId, outsider), (other.AccountId, other.OwnerId) })
        {
            using var provider = Provider(account, user);
            var read = () => OrgTreeTestHost.QueryAsync(provider, new GetPageActivityQuery(page));
            await read.Should().ThrowAsync<AppNotFound>();
        }
    }
}
