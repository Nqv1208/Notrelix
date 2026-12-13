using Notrelix.Application.Common.Auditing;
using Notrelix.Application.Tests.Features.Collaboration;
using Notrelix.Application.Features.Governance.Abstractions;
using Notrelix.Application.Features.Governance.ShareLinks.Commands.RotateShareLink;
using Notrelix.Domain.Common.Auditing;
using Notrelix.Domain.Governance.Permissions;
using Notrelix.Domain.Governance.ShareLinks;

namespace Notrelix.Application.Tests.Features.Governance;

public class RotateShareLinkHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 9, 12, 0, 0, TimeSpan.Zero);
    private readonly Guid _actorId = Guid.CreateVersion7();
    private readonly Guid _pageId = Guid.CreateVersion7();
    private readonly Mock<IAuditService> _audit = new();
    private readonly List<ShareLink> _links = [];
    private const string Kind = "documents.page";

    private ShareLink SeedLink(string token = "old-token")
    {
        var link = ShareLink.Create(Guid.CreateVersion7(), Guid.CreateVersion7(), ResourceKind.Create(Kind),
            _pageId, ShareLinkTokenHash.Create(token), ShareLinkAccessMode.Public,
            _actorId, Now, Now.AddDays(7), PermissionLevel.Viewer);
        _links.Add(link);
        return link;
    }

    private RotateShareLinkCommandHandler CreateSut()
    {
        var context = new Mock<IGovernanceDbContext>();
        context.Setup(c => c.ShareLinks).Returns(TestDbSet.Create(_links).Object);
        var currentUser = new Mock<ICurrentUser>();
        currentUser.Setup(u => u.UserId).Returns(_actorId);
        var clock = new Mock<IDateTimeProvider>();
        clock.Setup(c => c.UtcNow).Returns(Now.AddHours(1));
        return new RotateShareLinkCommandHandler(context.Object, currentUser.Object, clock.Object, _audit.Object);
    }

    private void VerifyAudit(Times times) => _audit.Verify(a => a.RecordAsync(It.IsAny<Guid>(), _actorId, "RotateShareLink",
        It.IsAny<ResourceRef>(), It.IsAny<AuditMetadata>(), AuditSeverity.Info, It.IsAny<string>(), It.IsAny<string>(),
        It.IsAny<CancellationToken>(), It.IsAny<AuditChange?>()), times);

    [Fact]
    public async Task Handle_ReplacesTheToken_SoTheOldOneNoLongerMatches_AndKeepsTheExpiry()
    {
        var link = SeedLink();
        var expiry = link.ExpiresAt;

        var result = await CreateSut().Handle(new RotateShareLinkCommand(Kind, _pageId, link.Id), CancellationToken.None);

        result.Succeeded.Should().BeTrue();
        var rawToken = result.Data!.RawToken;
        rawToken.Should().HaveLength(64).And.NotBe("old-token");
        link.TokenHash.Should().Be(ShareLinkTokenHash.Create(rawToken));
        link.TokenHash.Should().NotBe(ShareLinkTokenHash.Create("old-token"));
        link.Status.Should().Be(ShareLinkStatus.Active);
        link.ExpiresAt.Should().Be(expiry);
        result.Data.ShareLink.Id.Should().Be(link.Id);
        VerifyAudit(Times.Once());
    }

    [Fact]
    public async Task Handle_Twice_IssuesADifferentTokenEachTime()
    {
        var link = SeedLink();
        var sut = CreateSut();

        var first = await sut.Handle(new RotateShareLinkCommand(Kind, _pageId, link.Id), CancellationToken.None);
        var second = await sut.Handle(new RotateShareLinkCommand(Kind, _pageId, link.Id), CancellationToken.None);

        second.Data!.RawToken.Should().NotBe(first.Data!.RawToken);
        link.TokenHash.Should().Be(ShareLinkTokenHash.Create(second.Data.RawToken));
    }

    [Fact]
    public async Task Handle_TheAuditRowCarriesNeitherTheTokenNorItsDigest()
    {
        var link = SeedLink();
        AuditChange? recorded = null;
        _audit.Setup(a => a.RecordAsync(It.IsAny<Guid>(), _actorId, "RotateShareLink", It.IsAny<ResourceRef>(),
                It.IsAny<AuditMetadata>(), AuditSeverity.Info, It.IsAny<string>(), It.IsAny<string>(),
                It.IsAny<CancellationToken>(), It.IsAny<AuditChange?>()))
            .Callback<Guid, Guid, string, ResourceRef, AuditMetadata, AuditSeverity, string, string, CancellationToken, AuditChange?>(
                (_, _, _, _, _, _, _, _, _, change) => recorded = change)
            .Returns(Task.CompletedTask);

        var result = await CreateSut().Handle(new RotateShareLinkCommand(Kind, _pageId, link.Id), CancellationToken.None);

        var written = recorded!.Before + " " + recorded.After;
        written.Should().Contain(link.Id.ToString());
        written.Should().NotContain(result.Data!.RawToken).And.NotContain(link.TokenHash.Hash);
    }

    [Theory]
    [InlineData("disabled")]
    [InlineData("expired")]
    [InlineData("other-page")]
    [InlineData("unknown")]
    public async Task Handle_OfALinkThatDoesNotOpenThisResource_IsNotFound_AndNothingChanges(string shape)
    {
        var link = SeedLink();
        var before = link.TokenHash;
        if (shape == "disabled") link.Disable(_actorId, Now);
        if (shape == "expired") link.Expire(Now.AddMinutes(30));
        var statusBefore = link.Status;
        var pageId = shape == "other-page" ? Guid.CreateVersion7() : _pageId;
        var linkId = shape == "unknown" ? Guid.CreateVersion7() : link.Id;

        var act = () => CreateSut().Handle(new RotateShareLinkCommand(Kind, pageId, linkId), CancellationToken.None);

        await act.Should().ThrowAsync<Notrelix.Application.Common.Exceptions.NotFoundException>();
        link.TokenHash.Should().Be(before);
        link.Status.Should().Be(statusBefore);
        VerifyAudit(Times.Never());
    }
}
