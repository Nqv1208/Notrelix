using Notrelix.Application.Tests.Features.Collaboration;
using Notrelix.Application.Features.Governance.Abstractions;
using Notrelix.Application.Features.Governance.ShareLinks.Queries.ListShareLinks;
using Notrelix.Domain.Governance.Permissions;
using Notrelix.Domain.Governance.ShareLinks;

namespace Notrelix.Application.Tests.Features.Governance;

public class ListShareLinksQueryTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 6, 12, 0, 0, TimeSpan.Zero);
    private static readonly ResourceKind Page = ResourceKind.Create("documents.page");
    private readonly Guid _actorId = Guid.CreateVersion7();
    private readonly Guid _pageId = Guid.CreateVersion7();
    private readonly List<ShareLink> _links = [];

    private ShareLink Seed(Guid resourceId, DateTimeOffset createdAt, DateTimeOffset expiresAt, ResourceKind? kind = null)
    {
        var link = ShareLink.Create(Guid.CreateVersion7(), Guid.CreateVersion7(), kind ?? Page, resourceId,
            ShareLinkTokenHash.Create("hash-" + Guid.NewGuid().ToString("N")), ShareLinkAccessMode.Public,
            _actorId, createdAt, expiresAt, PermissionLevel.Viewer);
        _links.Add(link);
        return link;
    }

    private ListShareLinksQueryHandler CreateSut()
    {
        var context = new Mock<IGovernanceDbContext>();
        context.Setup(c => c.ShareLinks).Returns(TestDbSet.Create(_links).Object);
        var clock = new Mock<IDateTimeProvider>();
        clock.Setup(c => c.UtcNow).Returns(Now);
        return new ListShareLinksQueryHandler(context.Object, clock.Object);
    }

    [Fact]
    public async Task Handle_ListsOnlyTheOpenLinksOfThatResource_NewestFirst()
    {
        var older = Seed(_pageId, Now.AddDays(-2), Now.AddDays(5));
        var newer = Seed(_pageId, Now.AddDays(-1), Now.AddDays(30));
        Seed(_pageId, Now.AddDays(-3), Now.AddDays(-1));                          // expired
        Seed(_pageId, Now.AddDays(-4), Now.AddDays(9)).Disable(_actorId, Now);   // turned off
        Seed(Guid.CreateVersion7(), Now.AddDays(-1), Now.AddDays(9));            // another page
        Seed(_pageId, Now.AddDays(-1), Now.AddDays(9), ResourceKind.Create("work-management.board")); // another kind

        var result = await CreateSut().Handle(new ListShareLinksQuery("documents.page", _pageId), CancellationToken.None);

        result.Succeeded.Should().BeTrue();
        result.Data!.Select(l => l.Id).Should().Equal(newer.Id, older.Id);
        result.Data!.Should().OnlyContain(l => l.IsEnabled && l.ExpiresAt > Now && l.CreatedAt != null);
    }

    [Fact]
    public async Task Handle_StopsAtFiftyLinks()
    {
        for (var i = 0; i < 55; i++) Seed(_pageId, Now.AddMinutes(-i), Now.AddDays(7));

        var result = await CreateSut().Handle(new ListShareLinksQuery("documents.page", _pageId), CancellationToken.None);

        result.Data!.Should().HaveCount(50);
    }

    [Theory]
    [InlineData("documents.page", PermissionAction.SharePage)]
    [InlineData("work-management.board", PermissionAction.ShareBoardView)]
    public void TheListNeedsTheSameActionAsMakingALinkThere(string kind, PermissionAction action)
    {
        IRequirePermission query = new ListShareLinksQuery(kind, _pageId);

        query.Action.Should().Be(action, "a person who may not share the resource gets the pipeline's refusal, not an empty list");
    }
}
