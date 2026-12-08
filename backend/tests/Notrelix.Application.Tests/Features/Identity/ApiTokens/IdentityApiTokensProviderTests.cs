using Notrelix.Application.Features.Identity.ApiTokens.Services;
using Notrelix.Application.Features.Identity.Public.ApiTokens;
using Notrelix.Domain.Identity.Tokens;

namespace Notrelix.Application.Tests.Features.Identity.ApiTokens;

/// <summary>The person who leaves a workspace takes their tokens with them: only their active tokens in that workspace stop.</summary>
public class IdentityApiTokensProviderTests : IdentityHandlerTestBase
{
    private static readonly Guid AccountId = Guid.CreateVersion7();
    private static readonly Guid WorkspaceId = Guid.CreateVersion7();
    private static readonly Guid OtherWorkspaceId = Guid.CreateVersion7();
    private static readonly Guid Admin = Guid.CreateVersion7();

    private ApiToken Token(Guid userId, Guid workspaceId, string hash) =>
        ApiToken.Create(AccountId, workspaceId, userId, "Token", hash, null, userId, TestNow, TestNow.AddDays(30));

    private readonly Moq.Mock<Notrelix.Application.Common.Auditing.IAuditService> _audit = new();

    private IdentityApiTokensProvider Sut() => new(IdentityContextMock.Object, DateTimeProviderMock.Object, _audit.Object);

    [Fact]
    public async Task RevokeForMember_StopsThePersonsActiveTokensInThatWorkspaceOnly()
    {
        var leaver = Token(TestUserId, WorkspaceId, "h1");
        var leaverElsewhere = Token(TestUserId, OtherWorkspaceId, "h2");
        var colleague = Token(Guid.CreateVersion7(), WorkspaceId, "h3");
        SetupApiTokens(leaver, leaverElsewhere, colleague);

        var revoked = await Sut().RevokeForMemberAsync(
            TestUserId, WorkspaceId, Admin, MemberAccessEnd.Removed, CancellationToken.None);

        revoked.Should().Be(1);
        leaver.Status.Should().Be(ApiTokenStatus.Revoked);
        leaver.RevokedReason.Should().Be(ApiTokenRevokedReason.MemberRemoved);
        leaver.RevokedBy.Should().Be(Admin);
        leaver.RevokedAt.Should().Be(TestNow);
        leaverElsewhere.Status.Should().Be(ApiTokenStatus.Active, "the person is still a member of the other workspace");
        colleague.Status.Should().Be(ApiTokenStatus.Active);
    }

    [Fact]
    public async Task RevokeForMember_WritesOneRevocationRowPerToken_InTheWorkspace()
    {
        var leaver = Token(TestUserId, WorkspaceId, "h1");
        var leaverSecond = Token(TestUserId, WorkspaceId, "h2");
        SetupApiTokens(leaver, leaverSecond);

        await Sut().RevokeForMemberAsync(TestUserId, WorkspaceId, Admin, MemberAccessEnd.Removed, CancellationToken.None);

        _audit.Verify(a => a.RecordAsync(
            WorkspaceId, Admin, "RevokeApiToken", It.IsAny<Notrelix.Domain.SharedKernel.ResourceRef>(),
            It.IsAny<Notrelix.Domain.Common.Auditing.AuditMetadata>(), It.IsAny<Notrelix.Domain.Common.Auditing.AuditSeverity>(),
            It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>(), It.IsAny<Notrelix.Application.Common.Auditing.AuditChange?>()),
            Times.Exactly(2));
    }

    [Fact]
    public async Task RevokeForMember_RunTwice_RevokesNothingMoreAndKeepsTheFirstReason()
    {
        var leaver = Token(TestUserId, WorkspaceId, "h1");
        SetupApiTokens(leaver);
        await Sut().RevokeForMemberAsync(TestUserId, WorkspaceId, Admin, MemberAccessEnd.Suspended, CancellationToken.None);
        var version = leaver.Version;

        var again = await Sut().RevokeForMemberAsync(TestUserId, WorkspaceId, Admin, MemberAccessEnd.Removed, CancellationToken.None);

        again.Should().Be(0);
        leaver.RevokedReason.Should().Be(ApiTokenRevokedReason.MemberSuspended);
        leaver.Version.Should().Be(version);
    }

    [Fact]
    public async Task RevokeForMember_WithNoTokens_IsANoOp()
    {
        SetupApiTokens();

        var revoked = await Sut().RevokeForMemberAsync(
            TestUserId, WorkspaceId, Admin, MemberAccessEnd.Left, CancellationToken.None);

        revoked.Should().Be(0);
    }
}
