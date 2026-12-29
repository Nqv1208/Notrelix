using Notrelix.Application.Features.Accounts.Admin;
using Notrelix.Domain.Accounts.Audit;
using Notrelix.Domain.Accounts.Members;

namespace Notrelix.Application.Tests.Features.Accounts.Admin;

/// <summary>UC-ACC-H09: the Owner hands the Account to another active member (promote first, step down second, step-up proof).</summary>
public sealed class AccountOwnershipTransferTests : AccountAdminHandlerTestBase
{
    private TransferAccountOwnershipCommandHandler Handler() => new(Context, Store, StepUp.Object, Log, Request.Object, Clock.Object);

    private static TransferAccountOwnershipCommand Transfer(AccountMember target, bool keep, string proof = "good") =>
        new(target.Id, keep, target.Version, proof);

    [Fact]
    public async Task TransferAndStepDown_TheTargetIsOwner_TheCallerIsAdmin_PromotionComesFirst()
    {
        var self = AddMember(AccountRole.Owner, ActorId);
        var target = AddMember(AccountRole.Member);

        var result = await Handler().Handle(Transfer(target, keep: false), default);

        result.Succeeded.Should().BeTrue();
        target.Role.Should().Be(AccountRole.Owner);
        self.Role.Should().Be(AccountRole.Admin);
        Store.Grants.Should().Equal(
            (target.UserId, AccountRole.Owner, "Active"),
            (ActorId, AccountRole.Admin, "StepDown"));
        AuditKinds.Should().Equal(AccountAdminChangeKinds.OwnershipTransferred);
        Store.Locks.Should().Be(1);
    }

    [Fact]
    public async Task TransferAndKeep_BothAreOwners_NoStepDown()
    {
        var self = AddMember(AccountRole.Owner, ActorId);
        var target = AddMember(AccountRole.Admin);

        (await Handler().Handle(Transfer(target, keep: true), default)).Succeeded.Should().BeTrue();

        target.Role.Should().Be(AccountRole.Owner);
        self.Role.Should().Be(AccountRole.Owner);
        Store.Grants.Should().ContainSingle().Which.Should().Be((target.UserId, AccountRole.Owner, "Active"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("bad")]
    public async Task WithoutAValidStepUp_NothingChanges(string? proof)
    {
        var self = AddMember(AccountRole.Owner, ActorId);
        var target = AddMember(AccountRole.Member);

        var result = await Handler().Handle(Transfer(target, keep: false, proof!), default);

        result.Succeeded.Should().BeFalse();
        target.Role.Should().Be(AccountRole.Member);
        self.Role.Should().Be(AccountRole.Owner);
        Store.Grants.Should().BeEmpty();
        AuditKinds.Should().BeEmpty();
    }

    [Fact]
    public async Task AStaleVersion_ChangesNothing_AndSpendsNoProof()
    {
        AddMember(AccountRole.Owner, ActorId);
        var target = AddMember(AccountRole.Member);

        await FluentActions.Awaiting(() => Handler().Handle(new TransferAccountOwnershipCommand(target.Id, false, target.Version + 1, "good"), default))
            .Should().ThrowAsync<PreconditionFailedException>();

        target.Role.Should().Be(AccountRole.Member);
        StepUp.Verify(s => s.ConsumeAsync(It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<Notrelix.Application.Features.Identity.Security.DTOs.StepUpPurpose>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ATargetWhoIsAlreadyOwner_IsANoOp()
    {
        var self = AddMember(AccountRole.Owner, ActorId);
        var other = AddMember(AccountRole.Owner);

        (await Handler().Handle(Transfer(other, keep: false), default)).Succeeded.Should().BeTrue();

        self.Role.Should().Be(AccountRole.Owner, "a no-op never steps the caller down");
        Store.Grants.Should().BeEmpty();
        AuditKinds.Should().BeEmpty();
    }

    [Fact]
    public async Task HandingTheAccountToYourself_OrToASuspendedMember_IsRefused()
    {
        var self = AddMember(AccountRole.Owner, ActorId);
        var suspended = AddMember(AccountRole.Member);
        suspended.Suspend(ActorId, Now, activeOwnerCount: 1);
        Context.SaveChanges();

        (await Handler().Handle(Transfer(self, keep: false), default)).Succeeded.Should().BeFalse();
        (await Handler().Handle(Transfer(suspended, keep: false), default)).Succeeded.Should().BeFalse();

        suspended.Role.Should().Be(AccountRole.Member);
        self.Role.Should().Be(AccountRole.Owner);
        Store.Grants.Should().BeEmpty();
    }

    [Fact]
    public async Task AnAdmin_CannotTransferOwnership()
    {
        AddMember(AccountRole.Admin, ActorId);
        var target = AddMember(AccountRole.Member);

        await FluentActions.Awaiting(() => Handler().Handle(Transfer(target, keep: false), default))
            .Should().ThrowAsync<ForbiddenException>();

        target.Role.Should().Be(AccountRole.Member);
        Store.Grants.Should().BeEmpty();
    }
}
