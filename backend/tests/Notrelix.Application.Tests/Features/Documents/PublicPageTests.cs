using Notrelix.Application.Common.Data.Rls;
using Notrelix.Application.Common.SystemOperations;
using Notrelix.Application.Features.Accounts.Public.Status;
using Notrelix.Application.Features.Documents.Abstractions;
using Notrelix.Application.Features.Documents.Pages.Queries.GetPublicPage;
using Notrelix.Application.Features.Documents.Pages.Services;
using Notrelix.Application.Features.Governance.Public.ShareLinks;
using Notrelix.Application.Features.Governance.ShareLinks.Commands.CreateShareLink;
using Notrelix.Application.Features.Workspaces.Public.Sharing;
using Notrelix.Domain.Documents.Blocks;
using Notrelix.Domain.Documents.Pages;
using Notrelix.Domain.SharedKernel.Ordering;
using DomainJson = Notrelix.Domain.SharedKernel.JsonValue;
using TestDbSet = Notrelix.Application.Tests.Features.Collaboration.TestDbSet;

namespace Notrelix.Application.Tests.Features.Documents;

/// <summary>
/// A page read through a public link (owner decision 2026-12-06): what the visitor is shown and what they are not, and the
/// gate that turns a token into one page in a host with no database session context. The database path is proven on the
/// application role (<c>PublicPageLinkAppRoleTests</c>).
/// </summary>
public sealed class PublicPageTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 6, 9, 0, 0, TimeSpan.Zero);
    private static readonly Guid AccountId = Guid.CreateVersion7();
    private static readonly Guid WorkspaceId = Guid.CreateVersion7();
    private static readonly Guid UserId = Guid.CreateVersion7();
    private const string Token = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";

    private readonly Mock<IDocumentDbContext> _context = new();
    private readonly Mock<ICurrentTenantContext> _tenant = new();
    private readonly Mock<IRlsSessionContext> _rls = new();
    private readonly Mock<IPublicShareLinkFacts> _links = new();
    private readonly Mock<IWorkspaceSharingFacts> _sharing = new();
    private readonly Mock<IAccountStatusFacts> _account = new();
    private readonly List<Page> _pages = [];
    private readonly List<Block> _blocks = [];

    public PublicPageTests()
    {
        _context.Setup(c => c.Pages).Returns(TestDbSet.Create(_pages).Object);
        _context.Setup(c => c.Blocks).Returns(TestDbSet.Create(_blocks).Object);
        _sharing.Setup(s => s.FindAsync(WorkspaceId, It.IsAny<CancellationToken>())).ReturnsAsync(new WorkspaceSharingFacts(true, true));
        _account.Setup(a => a.GetAsync(AccountId, It.IsAny<CancellationToken>())).ReturnsAsync(AccountStatusFact.Active);
    }

    private Page OpenPage()
    {
        var page = Page.Create(AccountId, WorkspaceId, "Roadmap", UserId, Now);
        _pages.Add(page);
        _links.Setup(l => l.FindOpenPageLinkAsync(PublicShareLinkToken.Hash(Token), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PublicPageLinkFact(AccountId, WorkspaceId, page.Id));
        return page;
    }

    private PublicPageScope Scope() => new(_context.Object, _tenant.Object, _rls.Object, _links.Object, _sharing.Object, _account.Object);

    private Block AddBlock(Page page, BlockType type, string content, string position, string? properties = null)
    {
        var block = Block.CreateRoot(AccountId, WorkspaceId, page.Id, type, BlockContent.Create(DomainJson.Create(content)),
            FractionalIndex.Create(position), UserId, Now, properties is null ? null : BlockProperties.Create(DomainJson.Create(properties)));
        _blocks.Add(block);
        return block;
    }

    // ---- what the visitor is shown

    [Fact]
    public async Task TheVisitorGetsTheTextLikeBlocksInOrder_AndNoImageFileEmbedOrReference()
    {
        var page = OpenPage();
        AddBlock(page, BlockType.Text, """{"v":1,"runs":[{"text":"second","marks":[]}]}""", "a2");
        AddBlock(page, BlockType.Heading1, """{"v":1,"runs":[{"text":"first","marks":[]}]}""", "a1");
        foreach (var hidden in new[] { BlockType.Image, BlockType.File, BlockType.Video, BlockType.Board, BlockType.PageReference, BlockType.TableOfContents })
            AddBlock(page, hidden, "{}", "a9");

        var dto = (await new GetPublicPageQueryHandler(Scope(), _context.Object).Handle(new GetPublicPageQuery(Token), default)).Data!;

        dto.Title.Should().Be("Roadmap");
        dto.Blocks.Select(b => b.Type).Should().Equal("Heading1", "Text");
        typeof(PublicPageDto).GetProperties().Select(p => p.Name).Should().BeEquivalentTo("Title", "Icon", "UpdatedAt", "Blocks");
    }

    [Fact]
    public void TextKeepsItsFormatting_ButNeverAPersonOrPageMention()
    {
        var content = PublicPageContent.Content(
            """{"v":1,"pageMentionIds":["p1"],"runs":[{"text":"Ada","marks":[{"type":"bold"},{"type":"mention","userId":"u1"},{"type":"pageRef","pageId":"p1"},{"type":"link","href":"https://example.com"}]}]}""").GetRawText();

        content.Should().Contain("bold").And.Contain("link").And.Contain("https://example.com");
        content.Should().NotContain("mention").And.NotContain("u1").And.NotContain("pageRef").And.NotContain("p1");
    }

    [Fact]
    public void ATablesCellsAreCleanedToo()
    {
        var properties = PublicPageContent.Properties(
            """{"headerRow":true,"rows":[[{"runs":[{"text":"x","marks":[{"type":"mention","userId":"u1"},{"type":"italic"}]}]}]]}""").GetRawText();

        properties.Should().Contain("italic").And.Contain("headerRow").And.NotContain("mention").And.NotContain("u1");
    }

    // ---- the gate, where the host sets no database session context

    [Fact]
    public async Task AnOpenLink_OpensItsPage_AndAdoptsOnlyThatPagesTenant()
    {
        var page = OpenPage();

        (await Scope().OpenAsync(Token, default))!.Id.Should().Be(page.Id);

        _tenant.Verify(t => t.SetWorkspace(AccountId, WorkspaceId, null), Times.Once);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task ABlankToken_OpensNothing_AndTouchesNothing(string token)
    {
        OpenPage();

        (await Scope().OpenAsync(token, default)).Should().BeNull();

        _links.VerifyNoOtherCalls();
        _tenant.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task ATokenLongerThanAnyRealOne_OpensNothing_WithoutBeingHashed()
    {
        OpenPage();

        (await Scope().OpenAsync(new string('a', PublicShareLinkToken.MaxLength + 1), default)).Should().BeNull();

        _links.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task AnUnknownRevokedOrExpiredLink_OpensNothing()
    {
        OpenPage();
        _links.Setup(l => l.FindOpenPageLinkAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync((PublicPageLinkFact?)null);

        (await Scope().OpenAsync(Token, default)).Should().BeNull();

        _tenant.Verify(t => t.SetWorkspace(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<Guid?>()), Times.Never);
    }

    [Fact]
    public async Task WithPublicLinksOffOrTheWorkspaceInactive_OrTheAccountSuspended_OpensNothing()
    {
        OpenPage();
        _sharing.Setup(s => s.FindAsync(WorkspaceId, It.IsAny<CancellationToken>())).ReturnsAsync(new WorkspaceSharingFacts(true, false));
        (await Scope().OpenAsync(Token, default)).Should().BeNull();

        _sharing.Setup(s => s.FindAsync(WorkspaceId, It.IsAny<CancellationToken>())).ReturnsAsync(new WorkspaceSharingFacts(false, true));
        (await Scope().OpenAsync(Token, default)).Should().BeNull();

        _sharing.Setup(s => s.FindAsync(WorkspaceId, It.IsAny<CancellationToken>())).ReturnsAsync(new WorkspaceSharingFacts(true, true));
        _account.Setup(a => a.GetAsync(AccountId, It.IsAny<CancellationToken>())).ReturnsAsync(AccountStatusFact.Suspended);
        (await Scope().OpenAsync(Token, default)).Should().BeNull();
    }

    [Fact]
    public async Task ATrashedPage_IsNotServed_EvenThroughALiveLink()
    {
        var page = OpenPage();
        page.Archive(UserId, Now.AddMinutes(1));

        (await Scope().OpenAsync(Token, default)).Should().BeNull();
    }

    [Fact]
    public async Task WhereTheDatabaseDerivesTheScope_ItsAnswerDecides_AndTheFactsAreNeverAsked()
    {
        var page = OpenPage();
        _rls.SetupGet(r => r.IsSessionContextEnabled).Returns(true);
        _rls.Setup(r => r.EnterPublicPageScopeAsync(PublicShareLinkToken.Hash(Token), It.IsAny<SystemOperationReason>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PublicPageBinding(page.Id, AccountId, WorkspaceId));

        (await Scope().OpenAsync(Token, default))!.Id.Should().Be(page.Id);
        _links.Verify(l => l.FindOpenPageLinkAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);

        _rls.Setup(r => r.EnterPublicPageScopeAsync(It.IsAny<string>(), It.IsAny<SystemOperationReason>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((PublicPageBinding?)null);
        (await Scope().OpenAsync(Token, default)).Should().BeNull("the database refused the scope");
    }

    [Fact]
    public async Task TheQuery_OfATokenThatOpensNothing_IsNotFound_WithoutTheTokenInTheMessage()
    {
        var act = () => new GetPublicPageQueryHandler(Scope(), _context.Object).Handle(new GetPublicPageQuery(Token), default);

        (await act.Should().ThrowAsync<NotFoundException>()).Which.Message.Should().NotContain(Token);
    }

    // ---- who may ask for a public link

    [Theory]
    [InlineData("documents.page", "Viewer", "Public", true)]
    [InlineData("documents.page", "Viewer", "WorkspaceOnly", true)]
    [InlineData("work-management.board", "Viewer", "Public", false)]
    [InlineData("documents.page", "Commenter", "Public", false)]
    [InlineData("documents.page", "Viewer", "Anyone", false)]
    public void APublicLink_IsForAPageOnly_AndReadOnly(string kind, string level, string mode, bool valid)
    {
        var command = new CreateShareLinkCommand(kind, Guid.NewGuid(), level, DateTime.UtcNow.AddDays(1), mode);

        new CreateShareLinkCommandValidator().Validate(command).IsValid.Should().Be(valid);
    }

    [Fact]
    public void APublicLink_NeedsAnExpiry_AndTheDefaultModeStaysWorkspaceOnly()
    {
        new CreateShareLinkCommandValidator().Validate(new CreateShareLinkCommand("documents.page", Guid.NewGuid(), "Viewer", null, "Public")).IsValid.Should().BeFalse();
        new CreateShareLinkCommand("documents.page", Guid.NewGuid(), "Viewer", DateTime.UtcNow.AddDays(1)).AccessMode.Should().Be("WorkspaceOnly");
    }
}
