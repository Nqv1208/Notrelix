using Notrelix.Application.Features.Accounts.Admin;
using Notrelix.Application.Features.Accounts.Accounts.Commands.RenameAccount;

namespace Notrelix.Application.Tests.Features.Accounts.Admin;

/// <summary>
/// UC-ACC-D03/D04: closing and reopening are Owner only (ManageAccountLifecycle), and the one exception to the closed-account
/// write refusal is the Owner's reopen inside the window. Everything else on a Closed account stays refused.
/// </summary>
public sealed class AccountLifecycleAccessTests
{
    private static readonly AccessPolicyEngine Engine = new();
    private static readonly Guid Account = Guid.CreateVersion7();

    private static AccessFacts Facts(string role, bool closed, bool reopenable) => new(
        UserExists: true, EmailVerified: true, AccountExists: true, AccountMemberRole: role,
        WorkspaceExists: false, WorkspaceMemberRole: null, ResourceExists: false, ResourceAudience: null,
        ResourceMemberRole: null, HasExplicitResourcePermission: false, PermissionRules: [],
        SubscriptionRequirementSatisfied: false, FeatureEnabled: false, ActiveResourcePermissionRank: null, TargetPermissionRank: null)
    {
        AccountSuspended = closed,
        AccountReopenable = reopenable,
    };

    private static AccessDecision Decide(object request, AccessFacts facts)
    {
        var snapshot = new ExecutionContextSnapshot(Guid.NewGuid(), Account, null, null,
            ApplicationPrincipalKind.Authenticated, ApplicationScopeKind.Account, Guid.NewGuid().ToString("D"));
        return Engine.Evaluate(RequestDescriptorValidator.Create(request.GetType()), snapshot, facts, request);
    }

    private static ReopenAccountCommand Reopen() => new(Account, 1, "proof", "mistake");

    [Theory]
    [InlineData("Admin")]
    [InlineData("Member")]
    [InlineData("BillingAdmin")]
    [InlineData("SecurityAdmin")]
    public void ARoleWithoutManageAccountLifecycle_IsRefusedTheClose(string role) =>
        Decide(new CloseAccountCommand(Account, "Acme", 1, "proof"), Facts(role, closed: false, reopenable: false))
            .Kind.Should().Be(AccessDecisionKind.Forbidden);

    [Theory]
    [InlineData("Admin")]
    [InlineData("Member")]
    [InlineData("BillingAdmin")]
    [InlineData("SecurityAdmin")]
    public void ARoleWithoutManageAccountLifecycle_IsRefusedTheReopen_EvenInsideTheWindow(string role) =>
        Decide(Reopen(), Facts(role, closed: true, reopenable: true)).Kind.Should().Be(AccessDecisionKind.Forbidden);

    [Fact]
    public void TheOwner_CanClose() =>
        Decide(new CloseAccountCommand(Account, "Acme", 1, "proof"), Facts("Owner", closed: false, reopenable: false))
            .Kind.Should().Be(AccessDecisionKind.Allowed);

    [Fact]
    public void TheOwner_ReopensAClosedAccount_InsideTheWindow() =>
        Decide(Reopen(), Facts("Owner", closed: true, reopenable: true)).Kind.Should().Be(AccessDecisionKind.Allowed);

    [Fact]
    public void TheOwner_IsRefusedTheReopen_AfterTheWindow() =>
        Decide(Reopen(), Facts("Owner", closed: true, reopenable: false))
            .Should().Match<AccessDecision>(d => d.Kind == AccessDecisionKind.Forbidden && d.Code == AccessDenialCodes.AccountSuspended);

    [Fact]
    public void AnOperatorSuspendedAccount_IsNotReopenedByItsOwner() =>
        Decide(Reopen(), Facts("Owner", closed: true, reopenable: false)).Kind.Should().Be(AccessDecisionKind.Forbidden);

    [Theory]
    [InlineData("Owner")]
    [InlineData("Admin")]
    public void EveryOtherWriteOnAClosedAccount_StaysRefused_InsideTheWindow(string role)
    {
        var facts = Facts(role, closed: true, reopenable: true);
        Decide(new RenameAccountCommand(Account, "New", 1), facts).Code.Should().Be(AccessDenialCodes.AccountSuspended);
        Decide(new InviteToAccountCommand("a@x.com", "Member", null), facts).Code.Should().Be(AccessDenialCodes.AccountSuspended);
        Decide(new SetAccountDefaultRegionCommand(Account, "eu", 1), facts).Code.Should().Be(AccessDenialCodes.AccountSuspended);
        Decide(new CloseAccountCommand(Account, "Acme", 1, "proof"), facts).Kind.Should().Be(AccessDecisionKind.Forbidden);
    }

    [Fact]
    public void TheCloseImpactRead_IsOwnerOnlyAndStaysOpenOnAClosedAccount()
    {
        Decide(new GetAccountCloseImpactQuery(), Facts("Admin", closed: true, reopenable: true)).Kind.Should().Be(AccessDecisionKind.Forbidden);
        Decide(new GetAccountCloseImpactQuery(), Facts("Owner", closed: true, reopenable: true)).Kind.Should().Be(AccessDecisionKind.Allowed);
    }
}
