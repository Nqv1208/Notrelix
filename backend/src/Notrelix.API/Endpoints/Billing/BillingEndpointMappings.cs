using Notrelix.API.Endpoints.Billing.Invoices;
using Notrelix.API.Endpoints.Billing.Operations;
using Notrelix.API.Endpoints.Billing.Queries;
using Notrelix.API.Endpoints.Billing.Subscriptions;

namespace Notrelix.API.Endpoints.Billing;

public static class BillingEndpointMappings
{
    public static IEndpointRouteBuilder MapBillingEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app
            .MapGroup("/api/v1/workspaces/{workspaceId:guid}/billing")
            .WithTags("Billing")
            .WithOpenApi();

        group.MapListWorkspaceBillingCapabilities();
        group.MapGetWorkspaceBillingPlan();
        group.MapRequestEnterpriseContact();
        group.MapBillingOperations();
        group.MapBillingInvoices();
        group.MapGetWorkspaceBillingSubscription();
        group.MapBillingSubscriptionChanges();
        group.MapStartBillingTrial();
        group.MapPaymentMethods();
        group.MapInvoiceProfile();
        group.MapGetBillingUsage();

        // The Account-level reads of Billing name the Account in the route.
        app.MapGroup("/api/v1/accounts/{accountId:guid}/billing")
            .WithTags("Billing")
            .WithOpenApi()
            .MapGetAccountPlanLabel();

        return app;
    }
}
