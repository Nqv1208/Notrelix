using Notrelix.Application.Features.Accounts.Admin;
using Notrelix.Application.Features.Accounts.Public.Status;
using Notrelix.Application.Features.Identity.Security.DTOs;
using Notrelix.Domain.Accounts.Accounts;
using Notrelix.Domain.Accounts.Audit;
using Notrelix.Domain.Accounts.Members;

namespace Notrelix.Application.Tests.Features.Accounts.Admin;

/// <summary>UC-ACC-D03 and D04: the Owner closes and reopens the Account.</summary>
public sealed class AccountLifecycleAdminTests : AccountAdminHandlerTestBase
{
    private CloseAccountCommandHandler Close() => new(Context, StepUp.Object, Log, Request.Object, Clock.Object);
    private ReopenAccountCommandHandler Reopen() => new(Context, StepUp.Object, Log, Request.Object, Clock.Object);

    [Fact]
    public async Task TheOwner_Closes_WithTheNameAndAProof_AndOneAuditLineIsWritten()
    {
        var result = await Close().Handle(new CloseAccountCommand(Account.Id, "Acme", Account.Version, "good"), default);

        result.Succeeded.Should().BeTrue();
        Account.Status.Should().Be(AccountStatus.Closed);
        AuditKinds.Should().Equal(AccountAdminChangeKinds.AccountClosed);
    }

    [Fact]
    public async Task AWrongConfirmationName_ClosesNothing_AndSpendsNoProof()
    {
        var result = await Close().Handle(new CloseAccountCommand(Account.Id, "acme", Account.Version, "good"), default);

        result.TypedErrors.Single().Code.Should().Be(AccountAdminErrors.NameMismatch);
        Account.Status.Should().Be(AccountStatus.Active);
        StepUp.Verify(s => s.ConsumeAsync(It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<StepUpPurpose>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData("")]
    [InlineData("bad")]
    public async Task WithoutAValidStepUp_NothingCloses(string proof)
    {
        var result = await Close().Handle(new CloseAccountCommand(Account.Id, "Acme", Account.Version, proof), default);

        result.Succeeded.Should().BeFalse();
        Account.Status.Should().Be(AccountStatus.Active);
        AuditKinds.Should().BeEmpty();
    }

    [Fact]
    public async Task ClosingAClosedAccount_IsANoOp()
    {
        Account.Archive(ActorId, Now.AddDays(-1));
        var result = await Close().Handle(new CloseAccountCommand(Account.Id, "Acme", Account.Version, ""), default);
        result.Succeeded.Should().BeTrue();
        AuditKinds.Should().BeEmpty();
    }

    [Fact]
    public async Task TheOwner_Reopens_InsideTheWindow_WithTheActorAndTheReasonInTheAudit()
    {
        Account.Archive(ActorId, Now.AddDays(-5));

        var result = await Reopen().Handle(new ReopenAccountCommand(Account.Id, Account.Version, "good", "closed by mistake"), default);

        result.Succeeded.Should().BeTrue();
        Account.Status.Should().Be(AccountStatus.Active);
        var line = Context.AccountAdminChanges.Local.Single();
        line.Kind.Should().Be(AccountAdminChangeKinds.AccountReopened);
        line.ActorUserId.Should().Be(ActorId);
        line.Summary.Should().Contain("closed by mistake").And.Contain("5 days");
    }

    [Fact]
    public async Task Reopen_AfterTheWindow_IsRefused_AndTheAccountStaysClosed()
    {
        Account.Archive(ActorId, Now.AddDays(-(AccountClosurePolicy.ReopenWindowDays + 1)));

        await FluentActions.Awaiting(() => Reopen().Handle(new ReopenAccountCommand(Account.Id, Account.Version, "good", null), default))
            .Should().ThrowAsync<ForbiddenException>();
        Account.Status.Should().Be(AccountStatus.Closed);
        AuditKinds.Should().BeEmpty();
    }

    [Fact]
    public async Task ALaterWrite_DoesNotExtendTheReopenWindow()
    {
        Account.Archive(ActorId, Now.AddDays(-(AccountClosurePolicy.ReopenWindowDays + 1)));
        Account.UpdateDefaultRegion("eu", ActorId, Now);

        await FluentActions.Awaiting(() => Reopen().Handle(new ReopenAccountCommand(Account.Id, Account.Version, "good", null), default))
            .Should().ThrowAsync<ForbiddenException>();
        Account.Status.Should().Be(AccountStatus.Closed);
    }

    [Fact]
    public async Task Reopen_WithoutAStepUp_IsRefused()
    {
        Account.Archive(ActorId, Now.AddDays(-1));
        var result = await Reopen().Handle(new ReopenAccountCommand(Account.Id, Account.Version, "", null), default);
        result.Succeeded.Should().BeFalse();
        Account.Status.Should().Be(AccountStatus.Closed);
    }

    [Fact]
    public async Task ReopeningAnActiveAccount_IsANoOp()
    {
        var result = await Reopen().Handle(new ReopenAccountCommand(Account.Id, Account.Version, "", null), default);
        result.Succeeded.Should().BeTrue();
        AuditKinds.Should().BeEmpty();
    }

    [Fact]
    public async Task TheImpactPreview_CountsWhatClosingTouches()
    {
        AddMember(AccountRole.Owner, ActorId);
        AddMember(AccountRole.Member);
        var impact = await new GetAccountCloseImpactQueryHandler(Context, new FakeWorkspaces(Guid.NewGuid(), Guid.NewGuid()), Request.Object)
            .Handle(new GetAccountCloseImpactQuery(), default);

        impact.Data!.Should().Match<AccountCloseImpactDto>(i => i.Members == 2 && i.Workspaces == 2 && i.Name == "Acme" && i.ReopenWindowDays == 30);
    }
}
