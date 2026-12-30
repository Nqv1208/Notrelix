using Notrelix.Application.Features.Accounts.Admin;
using Notrelix.Domain.Accounts;
using Notrelix.Domain.Accounts.Audit;
using Notrelix.Domain.Accounts.Members;

namespace Notrelix.Application.Tests.Features.Accounts.Admin;

/// <summary>UC-ACC-H07 and H08: roles and standing of the Account's people.</summary>
public sealed class AccountMembersAdminTests : AccountAdminHandlerTestBase
{
    private ChangeAccountMemberRoleCommandHandler Role() => new(Context, Store, Log, Request.Object, Clock.Object);
    private SetAccountMemberStatusCommandHandler Status() => new(Context, Store, Log, Request.Object, Clock.Object);

    [Fact]
    public async Task AnOwner_ChangesARole_TheGrantIsProjected_AndOneAuditLineIsWritten()
    {
        SignInAs(AccountRole.Owner);
        var target = AddMember(AccountRole.Member);

        await Role().Handle(new ChangeAccountMemberRoleCommand(target.Id, "SecurityAdmin", target.Version), default);

        target.Role.Should().Be(AccountRole.SecurityAdmin);
        Store.Grants.Should().ContainSingle(g => g.UserId == target.UserId && g.Role == AccountRole.SecurityAdmin && g.State == "Active");
        AuditKinds.Should().Equal(AccountAdminChangeKinds.MemberRoleChanged);
        Store.Locks.Should().Be(1);
    }

    [Fact]
    public async Task TheSameRole_IsANoOp_WithNoGrantWriteAndNoAudit()
    {
        SignInAs(AccountRole.Owner);
        var target = AddMember(AccountRole.Admin);

        await Role().Handle(new ChangeAccountMemberRoleCommand(target.Id, "Admin", target.Version), default);

        Store.Grants.Should().BeEmpty();
        AuditKinds.Should().BeEmpty();
    }

    [Fact]
    public async Task AnAdmin_CannotMakeAnOwner_AndCannotDemoteOne()
    {
        SignInAs(AccountRole.Admin);
        var member = AddMember(AccountRole.Member);
        var owner = AddMember(AccountRole.Owner);

        await FluentActions.Awaiting(() => Role().Handle(new ChangeAccountMemberRoleCommand(member.Id, "Owner", member.Version), default))
            .Should().ThrowAsync<ForbiddenException>();
        await FluentActions.Awaiting(() => Role().Handle(new ChangeAccountMemberRoleCommand(owner.Id, "Member", owner.Version), default))
            .Should().ThrowAsync<ForbiddenException>();
        member.Role.Should().Be(AccountRole.Member);
        owner.Role.Should().Be(AccountRole.Owner);
        Store.Grants.Should().BeEmpty();
    }

    [Fact]
    public async Task TheLastOwner_CannotBeDemoted_ByThemselves()
    {
        var self = AddMember(AccountRole.Owner, ActorId);

        await FluentActions.Awaiting(() => Role().Handle(new ChangeAccountMemberRoleCommand(self.Id, "Admin", self.Version), default))
            .Should().ThrowAsync<Notrelix.Domain.Common.Exceptions.BusinessRuleException>()
            .Where(e => e.RuleCode == AccountRuleCodes.Accounts_Owner_CannotDowngradeLastOwner);
        self.Role.Should().Be(AccountRole.Owner);
    }

    [Fact]
    public async Task AnAdmin_CannotMakeAnOwner_TheRefusalCarriesTheOwnerOnlyCode()
    {
        SignInAs(AccountRole.Admin);
        var member = AddMember(AccountRole.Member);

        await FluentActions.Awaiting(() => Role().Handle(new ChangeAccountMemberRoleCommand(member.Id, "Owner", member.Version), default))
            .Should().ThrowAsync<ForbiddenException>().Where(e => e.Code == AccountAdminErrors.OwnerOnly);
    }

    [Fact]
    public async Task AnAdmin_CannotGrantAdmin()
    {
        SignInAs(AccountRole.Admin);
        var member = AddMember(AccountRole.Member);

        await FluentActions.Awaiting(() => Role().Handle(new ChangeAccountMemberRoleCommand(member.Id, "Admin", member.Version), default))
            .Should().ThrowAsync<ForbiddenException>().Where(e => e.Code == AccountAdminErrors.AdminOnlyByOwner);
        member.Role.Should().Be(AccountRole.Member);
        Store.Grants.Should().BeEmpty();
    }

    [Fact]
    public async Task AnAdmin_CannotDemoteAnAdmin()
    {
        SignInAs(AccountRole.Admin);
        var otherAdmin = AddMember(AccountRole.Admin);

        await FluentActions.Awaiting(() => Role().Handle(new ChangeAccountMemberRoleCommand(otherAdmin.Id, "Member", otherAdmin.Version), default))
            .Should().ThrowAsync<ForbiddenException>().Where(e => e.Code == AccountAdminErrors.AdminOnlyByOwner);
        otherAdmin.Role.Should().Be(AccountRole.Admin);
        Store.Grants.Should().BeEmpty();
    }

    [Fact]
    public async Task AnAdmin_CannotSuspendOrRemoveAnAdmin()
    {
        SignInAs(AccountRole.Admin);
        var otherAdmin = AddMember(AccountRole.Admin);

        foreach (var action in new[] { AccountMemberAction.Suspend, AccountMemberAction.Remove })
            await FluentActions.Awaiting(() => Status().Handle(new SetAccountMemberStatusCommand(otherAdmin.Id, action, otherAdmin.Version), default))
                .Should().ThrowAsync<ForbiddenException>().Where(e => e.Code == AccountAdminErrors.AdminOnlyByOwner);
        otherAdmin.Status.Should().Be(AccountMemberStatus.Active);
        Store.Grants.Should().BeEmpty();
    }

    [Fact]
    public async Task AnAdmin_CannotSuspendThemselves_BecauseTheyAreAnAdmin()
    {
        SignInAs(AccountRole.Admin);
        var self = Context.AccountMembers.Local.Single(m => m.UserId == ActorId);

        await FluentActions.Awaiting(() => Status().Handle(new SetAccountMemberStatusCommand(self.Id, AccountMemberAction.Suspend, self.Version), default))
            .Should().ThrowAsync<ForbiddenException>().Where(e => e.Code == AccountAdminErrors.AdminOnlyByOwner);
        self.Status.Should().Be(AccountMemberStatus.Active);
    }

    [Fact]
    public async Task AnOwner_GrantsDemotesSuspendsAndRemovesAnAdmin()
    {
        SignInAs(AccountRole.Owner);
        var promoted = AddMember(AccountRole.Member);
        var demoted = AddMember(AccountRole.Admin);
        var suspended = AddMember(AccountRole.Admin);
        var removed = AddMember(AccountRole.Admin);

        await Role().Handle(new ChangeAccountMemberRoleCommand(promoted.Id, "Admin", promoted.Version), default);
        await Role().Handle(new ChangeAccountMemberRoleCommand(demoted.Id, "Member", demoted.Version), default);
        await Status().Handle(new SetAccountMemberStatusCommand(suspended.Id, AccountMemberAction.Suspend, suspended.Version), default);
        await Status().Handle(new SetAccountMemberStatusCommand(removed.Id, AccountMemberAction.Remove, removed.Version), default);

        promoted.Role.Should().Be(AccountRole.Admin);
        demoted.Role.Should().Be(AccountRole.Member);
        suspended.Status.Should().Be(AccountMemberStatus.Suspended);
        removed.DeletedAt.Should().NotBeNull();
    }

    [Theory]
    [InlineData("Member")]
    [InlineData("BillingAdmin")]
    [InlineData("SecurityAdmin")]
    public async Task AnAdmin_StillGrantsAndChangesTheOrdinaryRoles(string role)
    {
        SignInAs(AccountRole.Admin);
        var member = AddMember(AccountRole.Member);

        await Role().Handle(new ChangeAccountMemberRoleCommand(member.Id, role, member.Version), default);

        member.Role.Should().Be(Enum.Parse<AccountRole>(role));
    }

    [Fact]
    public async Task NobodyChangesTheirOwnRoleOrStanding_EvenWithAnotherOwnerPresent()
    {
        var self = AddMember(AccountRole.Owner, ActorId);
        AddMember(AccountRole.Owner);

        await FluentActions.Awaiting(() => Role().Handle(new ChangeAccountMemberRoleCommand(self.Id, "Admin", self.Version), default))
            .Should().ThrowAsync<Notrelix.Domain.Common.Exceptions.BusinessRuleException>()
            .Where(e => e.RuleCode == AccountRuleCodes.Accounts_Member_CannotChangeOwnGrant);
        foreach (var action in new[] { AccountMemberAction.Suspend, AccountMemberAction.Remove })
            await FluentActions.Awaiting(() => Status().Handle(new SetAccountMemberStatusCommand(self.Id, action, self.Version), default))
                .Should().ThrowAsync<Notrelix.Domain.Common.Exceptions.BusinessRuleException>()
                .Where(e => e.RuleCode == AccountRuleCodes.Accounts_Member_CannotChangeOwnGrant);
        self.Role.Should().Be(AccountRole.Owner);
        Store.Grants.Should().BeEmpty();
    }

    [Fact]
    public async Task AStaleVersion_IsRefusedAndNothingChanges()
    {
        SignInAs(AccountRole.Owner);
        var target = AddMember(AccountRole.Member);

        await FluentActions.Awaiting(() => Role().Handle(new ChangeAccountMemberRoleCommand(target.Id, "Admin", target.Version + 5), default))
            .Should().ThrowAsync<PreconditionFailedException>();
        target.Role.Should().Be(AccountRole.Member);
    }

    [Fact]
    public async Task AnUnknownRoleWord_IsRefused()
    {
        SignInAs(AccountRole.Owner);
        var target = AddMember(AccountRole.Member);
        await FluentActions.Awaiting(() => Role().Handle(new ChangeAccountMemberRoleCommand(target.Id, "Root", target.Version), default))
            .Should().ThrowAsync<Notrelix.Application.Common.Exceptions.ValidationException>();
    }

    [Fact]
    public async Task ASuspendedMember_IsSuspendedInTheGrant_AndReactivatedBack()
    {
        SignInAs(AccountRole.Admin);
        var target = AddMember(AccountRole.Member);

        await Status().Handle(new SetAccountMemberStatusCommand(target.Id, AccountMemberAction.Suspend, target.Version), default);
        target.Status.Should().Be(AccountMemberStatus.Suspended);
        await Status().Handle(new SetAccountMemberStatusCommand(target.Id, AccountMemberAction.Reactivate, target.Version), default);
        target.Status.Should().Be(AccountMemberStatus.Active);

        Store.Grants.Select(g => g.State).Should().Equal("Suspended", "Active");
        AuditKinds.Should().BeEquivalentTo(AccountAdminChangeKinds.MemberSuspended, AccountAdminChangeKinds.MemberReactivated);
    }

    [Fact]
    public async Task ARemovedMember_LosesTheGrant_AndIsNotListed()
    {
        SignInAs(AccountRole.Owner);
        var target = AddMember(AccountRole.Member, email: "gone@x.com");

        await Status().Handle(new SetAccountMemberStatusCommand(target.Id, AccountMemberAction.Remove, target.Version), default);
        await Context.SaveChangesAsync();

        Store.Grants.Should().ContainSingle(g => g.UserId == target.UserId && g.State == "Removed");
        var list = await new ListAccountMembersQueryHandler(Context, Store, Request.Object).Handle(new ListAccountMembersQuery(), default);
        list.Data!.Items.Select(m => m.UserId).Should().NotContain(target.UserId);
    }

    private async Task<AccountMemberPageDto> List(ListAccountMembersQuery query) =>
        (await new ListAccountMembersQueryHandler(Context, Store, Request.Object).Handle(query, default)).Data!;

    [Fact]
    public async Task ThePeopleList_IsPagedAtFifty_WithACursorAndTheTotal()
    {
        SignInAs(AccountRole.Owner);
        for (var i = 0; i < 119; i++) AddMember(AccountRole.Member, email: $"p{i}@x.com");

        var first = await List(new ListAccountMembersQuery());
        var second = await List(new ListAccountMembersQuery(Cursor: first.NextCursor));
        var third = await List(new ListAccountMembersQuery(Cursor: second.NextCursor));

        first.Items.Should().HaveCount(50);
        first.Total.Should().Be(120);
        second.Items.Should().HaveCount(50);
        third.Items.Should().HaveCount(20);
        third.NextCursor.Should().BeNull();
        first.Items.Concat(second.Items).Concat(third.Items).Select(m => m.Id).Should().OnlyHaveUniqueItems();
    }

    [Fact]
    public async Task ThePeopleList_FiltersByRoleStatusAndSearchText()
    {
        SignInAs(AccountRole.Owner);
        var admin = AddMember(AccountRole.Admin, email: "ada@acme.com");
        var suspended = AddMember(AccountRole.Member, email: "sam@acme.com");
        AddMember(AccountRole.Member, email: "mia@other.org");
        await Status().Handle(new SetAccountMemberStatusCommand(suspended.Id, AccountMemberAction.Suspend, suspended.Version), default);
        await Context.SaveChangesAsync();

        (await List(new ListAccountMembersQuery(Role: "Admin"))).Items.Should().ContainSingle(m => m.Id == admin.Id);
        (await List(new ListAccountMembersQuery(Status: "Suspended"))).Items.Should().ContainSingle(m => m.Id == suspended.Id);
        (await List(new ListAccountMembersQuery(Search: "ACME.com"))).Items.Select(m => m.Email).Should().BeEquivalentTo(["ada@acme.com", "sam@acme.com"]);
        (await List(new ListAccountMembersQuery(Search: "nobody"))).Items.Should().BeEmpty();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(101)]
    public void ThePageSize_IsBetweenOneAndOneHundred(int limit) =>
        new ListAccountMembersQueryValidator().Validate(new ListAccountMembersQuery(Limit: limit)).IsValid.Should().BeFalse();

    [Fact]
    public async Task TheLastOwner_CanBeNeitherSuspendedNorRemoved()
    {
        var self = AddMember(AccountRole.Owner, ActorId);
        foreach (var action in new[] { AccountMemberAction.Suspend, AccountMemberAction.Remove })
            await FluentActions.Awaiting(() => Status().Handle(new SetAccountMemberStatusCommand(self.Id, action, self.Version), default))
                .Should().ThrowAsync<Notrelix.Domain.Common.Exceptions.BusinessRuleException>();
        self.Status.Should().Be(AccountMemberStatus.Active);
        self.IsDeleted.Should().BeFalse();
    }

    [Fact]
    public async Task AnAdmin_CannotSuspendOrRemoveAnOwner()
    {
        SignInAs(AccountRole.Admin);
        var owner = AddMember(AccountRole.Owner);
        AddMember(AccountRole.Owner);
        foreach (var action in new[] { AccountMemberAction.Suspend, AccountMemberAction.Remove })
            await FluentActions.Awaiting(() => Status().Handle(new SetAccountMemberStatusCommand(owner.Id, action, owner.Version), default))
                .Should().ThrowAsync<ForbiddenException>();
        owner.Status.Should().Be(AccountMemberStatus.Active);
    }

    [Fact]
    public async Task ARemovedMember_CannotBeReactivated()
    {
        SignInAs(AccountRole.Owner);
        var target = AddMember(AccountRole.Member);
        target.Remove(2, ActorId, Now);
        await Context.SaveChangesAsync();
        // A removed row is invisible to the administration (soft deleted), so a reactivate finds nothing: a new invitation is needed.
        await FluentActions.Awaiting(() => Status().Handle(new SetAccountMemberStatusCommand(target.Id, AccountMemberAction.Reactivate, target.Version), default))
            .Should().ThrowAsync<NotFoundException>();
    }
}
