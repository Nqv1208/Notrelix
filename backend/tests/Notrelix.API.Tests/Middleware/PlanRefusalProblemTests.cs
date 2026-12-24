using Microsoft.AspNetCore.Http;
using Notrelix.API.ErrorHandling;
using Notrelix.Application.Features.Billing.Public;
using Notrelix.Domain.Workspaces;

namespace Notrelix.API.Tests.Middleware;

/// <summary>
/// "Your plan does not include this" and "you are not allowed" are two different answers. Whatever refuses for the plan carries
/// one member, <c>planReason</c>, next to its own code; a missing permission never does.
/// </summary>
public class PlanRefusalProblemTests
{
    private static Microsoft.AspNetCore.Mvc.ProblemDetails Map(Exception exception) => ProblemDetailsMapper.Map(new DefaultHttpContext(), exception);

    [Fact]
    public void AFeatureThePlanLacks_SaysNotIncluded()
    {
        var problem = Map(new ForbiddenException("Custom roles are part of the Enterprise plan.", AccessDenialCodes.FeatureNotEnabled));

        problem.Status.Should().Be(StatusCodes.Status403Forbidden);
        problem.Extensions["errorCode"].Should().Be("plan.feature_not_enabled");
        problem.Extensions["planReason"].Should().Be("not_included");
    }

    [Fact]
    public void AMissingPermission_IsNeverAPlanRefusal()
    {
        Map(new ForbiddenException()).Extensions.Should().NotContainKey("planReason");
        Map(new ForbiddenException("The account is suspended.", AccessDenialCodes.AccountSuspended)).Extensions.Should().NotContainKey("planReason");
    }

    [Theory]
    [InlineData(BillingRefusal.LimitReached, "limit_reached")]
    [InlineData(BillingRefusal.NotIncluded, "not_included")]
    [InlineData(BillingRefusal.PaymentOverdue, "on_hold")]
    public void ARefusedSeat_CarriesItsRuleAndTheReason(BillingRefusal refusal, string reason)
    {
        var problem = Map(new Notrelix.Domain.Common.Exceptions.BusinessRuleException(
            WorkspaceRuleCodes.Workspaces_Member_SeatUnavailable, "No seat.", BillingRefusalReasons.Details(refusal)));

        problem.Status.Should().Be(StatusCodes.Status400BadRequest);
        problem.Extensions["ruleCode"].Should().Be("Workspaces_Member_SeatUnavailable");
        problem.Extensions["planReason"].Should().Be(reason);
    }

    [Fact]
    public void ALimitAnsweredAs422_KeepsItsOwnCode_AndCarriesTheReason()
    {
        var problem = Map(new UnprocessableException("Your plan allows 1 workspace.", "workspaces.workspace.plan-limit")
        {
            Extensions = BillingRefusalReasons.Details(BillingRefusal.LimitReached),
        });

        problem.Status.Should().Be(StatusCodes.Status422UnprocessableEntity);
        problem.Extensions["errorCode"].Should().Be("workspaces.workspace.plan-limit");
        problem.Extensions["planReason"].Should().Be("limit_reached");
        Map(new UnprocessableException("Bad content.", "some.code")).Extensions.Should().NotContainKey("planReason");
    }

    [Fact]
    public void BillingThatCannotAnswer_IsARetryable503_NotAnUnknownError()
    {
        var problem = Map(new BillingUnavailableException(new TimeoutException("connection string and host stay inside")));

        problem.Status.Should().Be(StatusCodes.Status503ServiceUnavailable);
        problem.Extensions["errorCode"].Should().Be("billing.unavailable");
        problem.Extensions["planReason"].Should().Be("unavailable");
        problem.Detail.Should().NotContain("connection string", "the cause is for the log, never for the caller");
    }
}
