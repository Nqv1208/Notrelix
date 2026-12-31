using Notrelix.Domain.Governance.Permissions;

namespace Notrelix.Application.Tests.Features.Billing;

/// <summary>Every billing request names a billing permission of its own: a paid feature or an Admin role gives neither.</summary>
public class BillingPermissionMapTests
{
    private static readonly string[] Views =
    [
        "GetBillingOperationQuery", "GetBillingUsageQuery", "GetInvoiceProfileQuery", "GetInvoiceQuery", "GetWorkspaceBillingCapabilitiesQuery", "GetWorkspaceBillingPlanQuery",
        "GetWorkspaceBillingSubscriptionQuery", "ListInvoicesQuery", "ListPaymentMethodsQuery", "PreviewSubscriptionEndQuery",
        "RequestInvoiceDocumentCommand",
    ];

    private static readonly string[] Changes =
    [
        "CancelDowngradeCommand", "CancelSubscriptionCommand", "ConfirmPaymentMethodSetupCommand", "OpenBillingPortalCommand", "PayInvoiceCommand",
        "RemovePaymentMethodCommand", "RequestEnterpriseContactCommand", "ResumeSubscriptionCommand", "SaveInvoiceProfileCommand",
        "ScheduleDowngradeCommand", "SetDefaultPaymentMethodCommand", "StartBillingCheckoutCommand", "StartBillingTrialCommand", "StartPaymentMethodSetupCommand",
    ];

    [Fact]
    public void EveryBillingRequest_NamesViewBillingToRead_AndManageBillingToChange()
    {
        var actual = typeof(IRequirePermission).Assembly.GetTypes()
            .Where(t => t.Namespace?.StartsWith("Notrelix.Application.Features.Billing.", StringComparison.Ordinal) == true
                && !t.IsAbstract && typeof(IRequirePermission).IsAssignableFrom(t))
            .ToDictionary(
                t => t.Name,
                t => ((IRequirePermission)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(t)).Action);

        // The one exception, by owner decision: the plan's name beside the Account for an Owner or Admin, with nothing else of it.
        actual.Remove("GetAccountPlanLabelQuery", out var label).Should().BeTrue();
        label.Should().Be(PermissionAction.ManageAccount);
        // Names only, so a person without billing rights knows whom to ask.
        actual.Remove("ListBillingManagersQuery", out var whom).Should().BeTrue();
        whom.Should().Be(PermissionAction.ViewMembers);
        actual.Should().BeEquivalentTo(Views.ToDictionary(n => n, _ => PermissionAction.ViewBilling)
            .Concat(Changes.ToDictionary(n => n, _ => PermissionAction.ManageBilling))
            .ToDictionary());
    }
}
