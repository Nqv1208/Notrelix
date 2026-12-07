using Notrelix.Application.Features.Accounts.Admin;
using Notrelix.Domain.Accounts;
using Notrelix.Domain.Accounts.Audit;
using Notrelix.Domain.Accounts.Domains;
using Microsoft.Extensions.Logging.Abstractions;

namespace Notrelix.Application.Tests.Features.Accounts.Admin;

/// <summary>UC-ACC-H17 region, H18 routes and H12 domain auto-join.</summary>
public sealed class AccountRegionRoutesAutoJoinTests : AccountAdminHandlerTestBase
{
    private SetAccountDefaultRegionCommandHandler Region() => new(Context, Log, Request.Object, Clock.Object);

    [Fact]
    public async Task ASupportedRegion_IsSet_WithAnAuditLine()
    {
        await Region().Handle(new SetAccountDefaultRegionCommand(Account.Id, "eu", Account.Version), default);
        Account.DefaultRegionCode.Should().Be("eu");
        AuditKinds.Should().Equal(AccountAdminChangeKinds.DefaultRegionChanged);
    }

    [Fact]
    public async Task AnUnsupportedRegion_IsRefused_WithNoChange_AndNoSilentSubstitute()
    {
        var result = await Region().Handle(new SetAccountDefaultRegionCommand(Account.Id, "mars", Account.Version), default);
        result.TypedErrors.Single().Code.Should().Be(AccountAdminErrors.RegionUnsupported);
        Account.DefaultRegionCode.Should().BeNull();
        Account.Version.Should().Be(1);
    }

    [Fact]
    public async Task TheSameRegion_IsANoOp_WithNoVersionAndNoAudit()
    {
        await Region().Handle(new SetAccountDefaultRegionCommand(Account.Id, "us", Account.Version), default);
        var version = Account.Version;
        Context.AccountAdminChanges.Local.Clear();
        await Region().Handle(new SetAccountDefaultRegionCommand(Account.Id, "us", version), default);
        Account.Version.Should().Be(version);
        AuditKinds.Should().BeEmpty();
    }

    private readonly Guid _ownWorkspace = Guid.CreateVersion7();
    private CreateAccountRouteCommandHandler Create() => new(Context, new FakeWorkspaces(_ownWorkspace), Log, Request.Object, Clock.Object);
    private ChangeAccountRouteCommandHandler Change() => new(Context, new FakeWorkspaces(_ownWorkspace), Log, Request.Object, Clock.Object);

    [Fact]
    public async Task ARouteLinksOnlyAWorkspaceOfThisAccount()
    {
        await FluentActions.Awaiting(() => Create().Handle(new CreateAccountRouteCommand("sales", Guid.NewGuid(), false), default))
            .Should().ThrowAsync<ConflictException>().Where(e => e.ErrorCode == AccountAdminErrors.RouteWorkspaceForeign);
        Context.WorkspaceRoutes.Local.Should().BeEmpty();

        var ok = await Create().Handle(new CreateAccountRouteCommand("Sales", _ownWorkspace, false), default);
        ok.Data!.WorkspaceId.Should().Be(_ownWorkspace);
        ok.Data.Slug.Should().Be("sales");
    }

    [Fact]
    public async Task LinkingARouteToAForeignWorkspace_IsRefused_AndTheLinkIsUnchanged()
    {
        var route = (await Create().Handle(new CreateAccountRouteCommand("sales", null, false), default)).Data!;
        await Context.SaveChangesAsync();

        await FluentActions.Awaiting(() => Change().Handle(new ChangeAccountRouteCommand(route.Id, AccountRouteChange.Link, Guid.NewGuid(), route.Version), default))
            .Should().ThrowAsync<ConflictException>();
        Context.WorkspaceRoutes.Local.Single().WorkspaceId.Should().BeNull();
    }

    [Fact]
    public async Task ASlugIsUniquePerAccount_AndMustBeWellFormed()
    {
        await Create().Handle(new CreateAccountRouteCommand("sales", null, false), default);
        await Context.SaveChangesAsync();
        await FluentActions.Awaiting(() => Create().Handle(new CreateAccountRouteCommand("SALES", null, false), default))
            .Should().ThrowAsync<ConflictException>().Where(e => e.ErrorCode == AccountAdminErrors.RouteSlugTaken);
        await FluentActions.Awaiting(() => Create().Handle(new CreateAccountRouteCommand("a b!", null, false), default))
            .Should().ThrowAsync<Notrelix.Application.Common.Exceptions.ValidationException>();
    }

    [Fact]
    public async Task OnlyOneRouteIsTheDefault_TheSecondMovesIt()
    {
        var first = (await Create().Handle(new CreateAccountRouteCommand("one", null, true), default)).Data!;
        await Context.SaveChangesAsync();
        var second = (await Create().Handle(new CreateAccountRouteCommand("two", null, false), default)).Data!;
        await Context.SaveChangesAsync();

        await Change().Handle(new ChangeAccountRouteCommand(second.Id, AccountRouteChange.MakeDefault, null, second.Version), default);

        Context.WorkspaceRoutes.Local.Where(r => r.IsDefault).Select(r => r.RouteSlug).Should().Equal("two");
        first.IsDefault.Should().BeTrue("the DTO is a snapshot");
    }

    private async Task<AccountDomain> Domain(bool verified, bool autoJoin = false)
    {
        var domain = AccountDomain.Create(Account.Id, "acme.com", ActorId, Now, "hash", "protected");
        if (verified) domain.Verify(Now, ActorId);
        if (autoJoin) domain.EnableAutoJoin(ActorId, Now);
        Context.AccountDomains.Add(domain);
        await Context.SaveChangesAsync();
        return domain;
    }

    private SetAccountDomainAutoJoinCommandHandler AutoJoin() => new(Context, Log, Request.Object, Clock.Object);

    [Fact]
    public async Task EnablingAutoJoinOnAnUnverifiedDomain_IsRefused()
    {
        var domain = await Domain(verified: false);
        await FluentActions.Awaiting(() => AutoJoin().Handle(new SetAccountDomainAutoJoinCommand(domain.Id, true, domain.Version), default))
            .Should().ThrowAsync<Notrelix.Domain.Common.Exceptions.BusinessRuleException>()
            .Where(e => e.RuleCode == AccountRuleCodes.Accounts_Domain_CannotEnableAutoJoinUnverified);
        domain.AutoJoinEnabled.Should().BeFalse();
    }

    [Fact]
    public async Task AutoJoin_IsOffByDefault_TurnsOnForAVerifiedDomain_AndRepeatingItIsANoOp()
    {
        var domain = await Domain(verified: true);
        domain.AutoJoinEnabled.Should().BeFalse();

        await AutoJoin().Handle(new SetAccountDomainAutoJoinCommand(domain.Id, true, domain.Version), default);
        domain.AutoJoinEnabled.Should().BeTrue();
        var audit = AuditKinds.Length;
        await AutoJoin().Handle(new SetAccountDomainAutoJoinCommand(domain.Id, true, domain.Version), default);

        AuditKinds.Length.Should().Be(audit);
        AuditKinds.Should().Equal(AccountAdminChangeKinds.DomainAutoJoinChanged);
    }

    [Fact]
    public async Task AutoJoin_WithAStaleVersion_IsRefused()
    {
        var domain = await Domain(verified: true);
        await FluentActions.Awaiting(() => AutoJoin().Handle(new SetAccountDomainAutoJoinCommand(domain.Id, true, 42), default))
            .Should().ThrowAsync<PreconditionFailedException>();
    }

    [Fact]
    public async Task TheSignInHook_NeverFails_WhenTheJoinErrors()
    {
        Store.JoinFails = new InvalidOperationException("database exploded");
        var hook = new AccountDomainAutoJoin(Store, NullLogger<AccountDomainAutoJoin>.Instance);

        await FluentActions.Awaiting(() => hook.TryJoinAsync(Guid.NewGuid(), Now, default)).Should().NotThrowAsync();
    }
}
