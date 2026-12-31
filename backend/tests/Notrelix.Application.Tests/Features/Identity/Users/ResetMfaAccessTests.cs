using Notrelix.Application.Features.Identity.Public.Access;
using Notrelix.Application.Features.Identity.Security.Abstractions;
using Notrelix.Application.Features.Identity.Users.Services;

namespace Notrelix.Application.Tests.Features.Identity.Users;

public class ResetMfaAccessTests : IdentityHandlerTestBase
{
    private IdentityUserAccessProvider CreateSut() => new(
        IdentityContextMock.Object, JwtBlacklistMock.Object, DateTimeProviderMock.Object, _store.Object, SecurityNoticeMock.Object, Mock.Of<Notrelix.Application.Common.Security.Auth.IPasswordHasher>());

    private readonly Mock<IMemberMfaResetStore> _store = new();

    private static readonly SecurityNoticeRecipient Recipient = new("member@example.com", "Member");

    [Fact]
    public async Task WhenTheDatabaseResets_TheIssuedTokensAreCutOff_AndThePersonIsMailed()
    {
        var workspace = Guid.CreateVersion7();
        var target = Guid.CreateVersion7();
        _store.Setup(s => s.ResetAsync(workspace, target, TestNow, It.IsAny<CancellationToken>())).ReturnsAsync(true);

        (await CreateSut().ResetMfaAsync(workspace, target, Recipient, CancellationToken.None)).Should().BeTrue();

        JwtBlacklistMock.Verify(b => b.RevokeUserBeforeAsync(target, TestNow, It.IsAny<TimeSpan>()), Times.Once);
        SecurityNoticeMock.Verify(n => n.QueueFor(target, Recipient.Email, Recipient.Name, SecurityNoticeKind.MfaReset, TestNow), Times.Once);
    }

    [Fact]
    public async Task WhenTheDatabaseRefuses_NothingElseHappens()
    {
        (await CreateSut().ResetMfaAsync(Guid.CreateVersion7(), Guid.CreateVersion7(), Recipient, CancellationToken.None)).Should().BeFalse();

        JwtBlacklistMock.VerifyNoOtherCalls();
        SecurityNoticeMock.VerifyNoOtherCalls();
    }
}
