using Notrelix.Application.Features.Accounts.Admin;
using Notrelix.Domain.Accounts.Audit;
using Notrelix.Domain.Accounts.Invitations;
using Notrelix.Domain.Accounts.Members;

namespace Notrelix.Application.Tests.Features.Accounts.Admin;

/// <summary>UC-ACC-H03, H04 and H06: invite, accept by link token, revoke.</summary>
public sealed class AccountInvitationsAdminTests : AccountAdminHandlerTestBase
{
    private InviteToAccountCommandHandler Invite() => new(Context, Store, new FakeTokens(), Log, Request.Object, Clock.Object);

    private AccountInvitation AddInvitation(AccountRole role)
    {
        var invitation = AccountInvitation.Create(
            Account.Id, "pending@x.com", role, ActorId, Now, TimeSpan.FromDays(7), new string('b', 64));
        Context.AccountInvitations.Add(invitation);
        Context.SaveChanges();
        return invitation;
    }

    [Fact]
    public async Task AnAdmin_Invites_OnePendingInvitation_TheHashIsStored_AndTheTokenIsReturnedOnce()
    {
        SignInAs(AccountRole.Admin);

        var result = await Invite().Handle(new InviteToAccountCommand(" New@X.com ", "Member", null), default);
        await Context.SaveChangesAsync();

        var stored = Context.AccountInvitations.Should().ContainSingle().Subject;
        stored.TokenHash.Should().Be(new string('a', 64));
        stored.Email.Should().Be("new@x.com");
        stored.ExpiresAt.Should().Be(Now.AddDays(7));
        result.Data!.Token.Should().Be("raw-token");
        result.Data.Existing.Should().BeFalse();
        AuditKinds.Should().Equal(AccountAdminChangeKinds.InvitationCreated);
        Context.AccountAdminChanges.Local.Single().Summary.Should().NotContain("raw-token").And.NotContain("new@x.com");
    }

    [Fact]
    public async Task TheSameEmailAgain_ReturnsTheSameInvitation_WithNoSecondRowAndNoToken()
    {
        SignInAs(AccountRole.Admin);
        var first = await Invite().Handle(new InviteToAccountCommand("a@x.com", "Member", null), default);
        await Context.SaveChangesAsync();

        var second = await Invite().Handle(new InviteToAccountCommand("A@x.com", "Member", 3), default);

        second.Data!.Invitation.Id.Should().Be(first.Data!.Invitation.Id);
        second.Data.Token.Should().BeNull();
        second.Data.Existing.Should().BeTrue();
        Context.AccountInvitations.Local.Should().HaveCount(1);
    }

    [Fact]
    public async Task AnExistingMember_GetsAClearAlreadyAMember_AndNoInvitation()
    {
        SignInAs(AccountRole.Owner);
        AddMember(AccountRole.Member, email: "here@x.com");

        await FluentActions.Awaiting(() => Invite().Handle(new InviteToAccountCommand("HERE@x.com", "Member", null), default))
            .Should().ThrowAsync<ConflictException>().Where(e => e.ErrorCode == AccountAdminErrors.AlreadyMember);
        Context.AccountInvitations.Local.Should().BeEmpty();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(31)]
    [InlineData(-3)]
    public async Task AnExpiryOutsideOneToThirtyDays_IsRefused(int days)
    {
        SignInAs(AccountRole.Owner);
        await FluentActions.Awaiting(() => Invite().Handle(new InviteToAccountCommand("a@x.com", "Member", days), default))
            .Should().ThrowAsync<Notrelix.Application.Common.Exceptions.ValidationException>();
    }

    [Fact]
    public async Task OnlyAnOwner_InvitesAnOwner()
    {
        SignInAs(AccountRole.Admin);
        await FluentActions.Awaiting(() => Invite().Handle(new InviteToAccountCommand("a@x.com", "Owner", null), default))
            .Should().ThrowAsync<ForbiddenException>();
        Context.AccountInvitations.Local.Should().BeEmpty();
    }

    [Fact]
    public async Task AnAdmin_CannotInviteAsAdmin()
    {
        SignInAs(AccountRole.Admin);
        await FluentActions.Awaiting(() => Invite().Handle(new InviteToAccountCommand("a@x.com", "Admin", null), default))
            .Should().ThrowAsync<ForbiddenException>().Where(e => e.Code == AccountAdminErrors.AdminOnlyByOwner);
        Context.AccountInvitations.Local.Should().BeEmpty();
    }

    [Fact]
    public async Task AnOwner_InvitesAsAdmin()
    {
        SignInAs(AccountRole.Owner);
        var result = await Invite().Handle(new InviteToAccountCommand("a@x.com", "Admin", null), default);
        await Context.SaveChangesAsync();

        result.Succeeded.Should().BeTrue();
        Context.AccountInvitations.Local.Single().Role.Should().Be(AccountRole.Admin);
    }

    [Fact]
    public async Task AnAdmin_CannotRevokeAnAdminInvitation_AndItStaysPending()
    {
        SignInAs(AccountRole.Admin);
        var invitation = AddInvitation(AccountRole.Admin);
        var handler = new RevokeAccountInvitationCommandHandler(Context, Log, Request.Object, Clock.Object);

        await FluentActions.Awaiting(() => handler.Handle(new RevokeAccountInvitationCommand(invitation.Id, invitation.Version), default))
            .Should().ThrowAsync<ForbiddenException>().Where(e => e.Code == AccountAdminErrors.AdminOnlyByOwner);
        invitation.Status.Should().Be(AccountInvitationStatus.Pending);
    }

    [Fact]
    public async Task AnOwner_RevokesAnAdminInvitation()
    {
        SignInAs(AccountRole.Owner);
        var invitation = AddInvitation(AccountRole.Admin);
        var handler = new RevokeAccountInvitationCommandHandler(Context, Log, Request.Object, Clock.Object);

        await handler.Handle(new RevokeAccountInvitationCommand(invitation.Id, invitation.Version), default);

        invitation.Status.Should().Be(AccountInvitationStatus.Revoked);
    }

    [Fact]
    public async Task Revoke_EndsTheInvitation_AndRepeatingItIsANoOp()
    {
        SignInAs(AccountRole.Admin);
        var made = await Invite().Handle(new InviteToAccountCommand("a@x.com", "Member", null), default);
        await Context.SaveChangesAsync();
        var handler = new RevokeAccountInvitationCommandHandler(Context, Log, Request.Object, Clock.Object);
        var version = made.Data!.Invitation.Version;

        await handler.Handle(new RevokeAccountInvitationCommand(made.Data.Invitation.Id, version), default);
        Context.AccountInvitations.Local.Single().Status.Should().Be(AccountInvitationStatus.Revoked);
        var auditAfterFirst = AuditKinds.Length;
        await handler.Handle(new RevokeAccountInvitationCommand(made.Data.Invitation.Id, Context.AccountInvitations.Local.Single().Version), default);

        AuditKinds.Length.Should().Be(auditAfterFirst);
        AuditKinds.Should().Contain(AccountAdminChangeKinds.InvitationRevoked);
    }

    [Fact]
    public async Task Revoke_WithAStaleVersion_ChangesNothing()
    {
        SignInAs(AccountRole.Admin);
        var made = await Invite().Handle(new InviteToAccountCommand("a@x.com", "Member", null), default);
        await Context.SaveChangesAsync();
        var handler = new RevokeAccountInvitationCommandHandler(Context, Log, Request.Object, Clock.Object);

        await FluentActions.Awaiting(() => handler.Handle(new RevokeAccountInvitationCommand(made.Data!.Invitation.Id, 99), default))
            .Should().ThrowAsync<PreconditionFailedException>();
        Context.AccountInvitations.Local.Single().Status.Should().Be(AccountInvitationStatus.Pending);
    }

    private AcceptAccountInvitationCommandHandler Accept() => new(Store, new FakeTokens(), Request.Object, Clock.Object);

    [Fact]
    public async Task Accept_WhenTheDatabaseClaimsIt_ReturnsTheAccount()
    {
        Store.Accept = hash => hash == new string('a', 64) ? new AcceptedAccountInvitation(Account.Id, false) : null;
        var result = await Accept().Handle(new AcceptAccountInvitationCommand("raw-token"), default);
        result.Succeeded.Should().BeTrue();
        result.Data!.AccountId.Should().Be(Account.Id);
    }

    [Theory]
    [InlineData("raw-token")]
    [InlineData("not-a-token")]
    [InlineData("")]
    public async Task Accept_EveryRefusal_IsTheSameGenericAnswer(string token)
    {
        // The store answers null for unknown, used, revoked, expired and another address alike.
        var result = await Accept().Handle(new AcceptAccountInvitationCommand(token), default);
        result.Succeeded.Should().BeFalse();
        result.TypedErrors.Single().Code.Should().Be(AccountAdminErrors.InvitationInvalid);
        result.TypedErrors.Single().Message.Should().Be("This invitation is no longer valid.");
    }
}
