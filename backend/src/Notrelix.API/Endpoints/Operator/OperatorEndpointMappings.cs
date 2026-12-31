using Notrelix.API.Contracts.Operator;
using Notrelix.API.RateLimiting;
using Notrelix.API.Security;
using Notrelix.Application.Features.Accounts.Operator;
using Notrelix.Application.Features.Analytics.Operator;
using Notrelix.Application.Features.Automation.Operator;
using Notrelix.Application.Features.Billing.Operator;
using Notrelix.Application.Features.Billing.Usage;
using Notrelix.Application.Features.Identity.Operator;
using Notrelix.Application.Features.Operators.Audit;
using Notrelix.Application.Features.Operators.Auth;
using Notrelix.Application.Features.Operators.Public.DeadLetters;
using Notrelix.Application.Features.Operators.Public.Principal;
using Notrelix.Infrastructure.Operators;

namespace Notrelix.API.Endpoints.Operator;

/// <summary>
/// The platform operator console API. Operators sign in with a password and receive a token no tenant route
/// accepts; every other route here refuses a tenant token. The operator never reads tenant content: the account
/// list shows identity and status, the detail adds two counts, and the audit trail shows what operators changed.
/// </summary>
public static class OperatorEndpointMappings
{
    public static IEndpointRouteBuilder MapOperatorEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPublicPost("/operator/v1/auth/sign-in", SignInAsync)
            .WithMetadata(new OperatorEndpointAttribute(), new RateLimitPolicyAttribute("OperatorSignInByIp"))
            .WithName("Operator.Auth.SignIn")
            .WithTags("Operator")
            .WithSummary("Sign a platform operator in with a password")
            .Produces<OperatorSessionDto>()
            .ProducesProblem(StatusCodes.Status401Unauthorized);

        var group = app.MapGroup("/operator/v1").WithTags("Operator").AddEndpointFilter<OperatorSessionFilter>();

        group.MapOperatorGet("/auth/me", (ICurrentOperator current) =>
                Results.Ok(new OperatorProfileDto(current.OperatorId, current.Email, current.DisplayName)))
            .WithName("Operator.Auth.Me").WithSummary("The signed-in operator")
            .Produces<OperatorProfileDto>();

        // ── Accounts ────────────────────────────────────────
        group.MapOperatorGet("/accounts", async (string? search, int? skip, int? take, OperatorAccountService accounts, CancellationToken ct) =>
                Results.Ok(await accounts.ListAsync(search, skip ?? 0, take ?? 25, ct)))
            .WithName("Operator.Account.List").WithSummary("List accounts (identity and status only)")
            .Produces<OperatorAccountPageDto>();

        group.MapOperatorGet("/accounts/{accountId:guid}", async (Guid accountId, OperatorAccountService accounts, CancellationToken ct) =>
                Results.Ok(await accounts.GetAsync(accountId, ct)))
            .WithName("Operator.Account.Get").WithSummary("One account with its member and workspace counts")
            .Produces<OperatorAccountDetailDto>();

        group.MapOperatorPost("/accounts/{accountId:guid}/suspend", async (Guid accountId, OperatorReasonRequest request, OperatorAccountService accounts, CancellationToken ct) =>
                Results.Ok(await accounts.SuspendAsync(accountId, request.Reason, request.ExpectedVersion, ct)))
            .WithName("Operator.Account.Suspend").WithSummary("Suspend an account: read-only for its members, nothing deleted")
            .Produces<OperatorAccountDto>();

        group.MapOperatorPost("/accounts/{accountId:guid}/lift-suspension", async (Guid accountId, OperatorReasonRequest request, OperatorAccountService accounts, CancellationToken ct) =>
                Results.Ok(await accounts.LiftSuspensionAsync(accountId, request.Reason, request.ExpectedVersion, ct)))
            .WithName("Operator.Account.LiftSuspension").WithSummary("Lift an account's suspension")
            .Produces<OperatorAccountDto>();

        // ── Billing of one account ──────────────────────────
        group.MapOperatorPost("/billing/account-plans", async (OperatorAccountPlansRequest request, OperatorAccountBillingService billing, CancellationToken ct) =>
                Results.Ok(await billing.GetPlansAsync(request.AccountIds ?? [], ct)))
            .WithName("Operator.Billing.AccountPlans").WithSummary("The plan each listed account is on")
            .Produces<IReadOnlyList<OperatorAccountPlanDto>>();

        group.MapOperatorGet("/accounts/{accountId:guid}/billing", async (Guid accountId, OperatorAccountBillingService billing, CancellationToken ct) =>
                Results.Ok(await billing.GetAsync(accountId, ct)))
            .WithName("Operator.Billing.Get").WithSummary("An account's plan, subscription and entitlement overrides")
            .Produces<OperatorAccountBillingDto>();

        group.MapOperatorPut("/accounts/{accountId:guid}/billing/plan", async (Guid accountId, OperatorChangePlanRequest request, OperatorAccountBillingService billing, CancellationToken ct) =>
                Results.Ok(await billing.ChangePlanAsync(accountId, request.PlanId, request.Reason, request.ExpectedVersion, request.OperationId, ct)))
            .WithMetadata(new RateLimitPolicyAttribute("OperatorBillingByIp"))
            .WithName("Operator.Billing.ChangePlan").WithSummary("Move an account to a catalog plan revision")
            .Produces<OperatorAccountBillingDto>();

        group.MapOperatorGet("/accounts/{accountId:guid}/billing/invoices", async (Guid accountId, OperatorInvoiceService invoices, CancellationToken ct) =>
                Results.Ok(await invoices.ListAsync(accountId, ct)))
            .WithName("Operator.Billing.Invoices.List").WithSummary("An account's invoices, newest first")
            .Produces<IReadOnlyList<OperatorInvoiceDto>>();

        group.MapOperatorPost("/accounts/{accountId:guid}/billing/invoices/{invoiceId:guid}/void", async (Guid accountId, Guid invoiceId, OperatorVoidInvoiceRequest request, OperatorInvoiceService invoices, CancellationToken ct) =>
                Results.Ok(await invoices.VoidAsync(accountId, invoiceId, request.Reason, request.ExpectedVersion, request.OperationId, ct)))
            .WithMetadata(new RateLimitPolicyAttribute("OperatorBillingByIp"))
            .WithName("Operator.Billing.Invoices.Void").WithSummary("Void an invoice that is not paid")
            .Produces<OperatorInvoiceDto>();

        group.MapOperatorPost("/accounts/{accountId:guid}/billing/invoices/{invoiceId:guid}/credit", async (Guid accountId, Guid invoiceId, OperatorCreditInvoiceRequest request, OperatorInvoiceService invoices, CancellationToken ct) =>
                Results.Ok(await invoices.CreditAsync(accountId, invoiceId, request.Amount, request.Reason, request.ExpectedVersion, request.OperationId, ct)))
            .WithMetadata(new RateLimitPolicyAttribute("OperatorBillingByIp"))
            .WithName("Operator.Billing.Invoices.Credit").WithSummary("Credit part or all of a paid invoice to the customer's balance")
            .Produces<OperatorInvoiceDto>();

        group.MapOperatorPost("/accounts/{accountId:guid}/billing/usage/repair", async (Guid accountId, OperatorRepairUsageRequest request, OperatorUsageService usage, CancellationToken ct) =>
                Results.Ok(await usage.RepairAsync(accountId, request.Reason, ct)))
            .WithMetadata(new RateLimitPolicyAttribute("OperatorBillingByIp"))
            .WithName("Operator.Billing.Usage.Repair").WithSummary("Recompute an account's usage totals from the ledger and its rule capacity from its rules")
            .Produces<IReadOnlyList<UsageDifference>>();

        group.MapOperatorPost("/accounts/{accountId:guid}/billing/usage/corrections", async (Guid accountId, OperatorCorrectUsageRequest request, OperatorUsageService usage, CancellationToken ct) =>
                Results.Ok(await usage.CorrectAsync(accountId, request.ExecutionId, request.Quantity, request.Reason, request.OperationId, ct)))
            .WithMetadata(new RateLimitPolicyAttribute("OperatorBillingByIp"))
            .WithName("Operator.Billing.Usage.Correct").WithSummary("Correct one counted automation run by appending a compensating row")
            .Produces<UsageCorrection>();

        group.MapOperatorPost("/accounts/{accountId:guid}/billing/terminate", async (Guid accountId, OperatorReasonRequest request, OperatorAccountBillingService billing, CancellationToken ct) =>
                Results.Ok(await billing.TerminateSubscriptionAsync(accountId, request.Reason, request.ExpectedVersion, ct)))
            .WithName("Operator.Billing.Terminate").WithSummary("End an account's subscription now")
            .Produces<OperatorAccountBillingDto>();

        group.MapOperatorPost("/accounts/{accountId:guid}/billing/overrides", async (Guid accountId, OperatorGrantOverrideRequest request, OperatorAccountBillingService billing, CancellationToken ct) =>
                Results.Ok(await billing.GrantOverrideAsync(
                    accountId, new OperatorOverrideInput(request.FeatureCode, request.IsUnlimited, request.Limit, request.ExpiresAt, request.Reason), ct)))
            .WithName("Operator.Billing.GrantOverride").WithSummary("Grant a manual entitlement override")
            .Produces<OperatorAccountBillingDto>();

        group.MapOperatorPost("/billing/overrides/{entitlementId:guid}/revoke", async (Guid entitlementId, OperatorReasonRequest request, OperatorAccountBillingService billing, CancellationToken ct) =>
                Results.Ok(await billing.RevokeOverrideAsync(entitlementId, request.Reason, request.ExpectedVersion, ct)))
            .WithName("Operator.Billing.RevokeOverride").WithSummary("Revoke a manual entitlement override")
            .Produces<OperatorAccountBillingDto>();

        // ── Plan catalog ────────────────────────────────────
        group.MapOperatorGet("/billing/plans", async (OperatorPlanCatalogService plans, CancellationToken ct) =>
                Results.Ok(await plans.ListAsync(ct)))
            .WithName("Operator.Billing.Plans.List").WithSummary("Every revision of every plan family")
            .Produces<IReadOnlyList<OperatorPlanDto>>();

        group.MapOperatorGet("/billing/sales-requests", async (OperatorSalesRequestService requests, CancellationToken ct) =>
                Results.Ok(await requests.ListAsync(ct)))
            .WithName("Operator.Billing.SalesRequests.List").WithSummary("The contact-sales requests tenants stored, newest first")
            .Produces<IReadOnlyList<OperatorSalesRequestDto>>();

        group.MapOperatorPost("/billing/plans", async (OperatorPlanRevisionRequest request, OperatorPlanCatalogService plans, CancellationToken ct) =>
                Results.Ok(await plans.CreateRevisionAsync(new OperatorPlanRevisionInput(
                    request.FamilyKey, request.Revision, request.Name, request.Tier, request.PriceAmount, request.Currency, request.Period,
                    (request.Limits ?? []).Select(l => new OperatorPlanLimitDto(l.FeatureCode, l.IsUnlimited, l.Limit)).ToList(),
                    request.Reason), ct)))
            .WithName("Operator.Billing.Plans.CreateRevision").WithSummary("Publish a new plan revision")
            .Produces<OperatorPlanDto>();

        group.MapOperatorPost("/billing/plans/{planId:guid}/deprecate", async (Guid planId, OperatorReasonRequest request, OperatorPlanCatalogService plans, CancellationToken ct) =>
                Results.Ok(await plans.DeprecateAsync(planId, request.Reason, request.ExpectedVersion, ct)))
            .WithName("Operator.Billing.Plans.Deprecate").WithSummary("Stop selling a plan revision")
            .Produces<OperatorPlanDto>();

        group.MapOperatorPost("/billing/plans/{planId:guid}/archive", async (Guid planId, OperatorReasonRequest request, OperatorPlanCatalogService plans, CancellationToken ct) =>
                Results.Ok(await plans.ArchiveAsync(planId, request.Reason, request.ExpectedVersion, ct)))
            .WithName("Operator.Billing.Plans.Archive").WithSummary("Archive a plan revision")
            .Produces<OperatorPlanDto>();

        // ── Dead-lettered outbox messages ───────────────────
        group.MapOperatorGet("/outbox/dead-letters", async (int? take, IOperatorDeadLetters deadLetters, CancellationToken ct) =>
                Results.Ok(await deadLetters.ListAsync(take ?? 50, ct)))
            .WithName("Operator.Outbox.DeadLetters.List").WithSummary("Dead-lettered outbox messages, oldest first (metadata only, never a payload)")
            .Produces<IReadOnlyList<OperatorDeadLetterDto>>();

        group.MapOperatorPost("/outbox/dead-letters/{id:guid}/requeue", async (Guid id, OperatorDeadLetterReasonRequest request, IOperatorDeadLetters deadLetters, CancellationToken ct) =>
                Results.Ok(await deadLetters.RequeueAsync(id, request.Reason, ct)))
            .WithName("Operator.Outbox.DeadLetters.Requeue").WithSummary("Give a dead letter a fresh retry budget; it keeps its event id")
            .Produces<OperatorDeadLetterDto>();

        group.MapOperatorPost("/outbox/dead-letters/{id:guid}/discard", async (Guid id, OperatorDeadLetterReasonRequest request, IOperatorDeadLetters deadLetters, CancellationToken ct) =>
                Results.Ok(await deadLetters.DiscardAsync(id, request.Reason, ct)))
            .WithName("Operator.Outbox.DeadLetters.Discard").WithSummary("Settle a dead letter without delivering it; the row stays as evidence")
            .Produces<OperatorDeadLetterDto>();

        // ── Analytics projections ───────────────────────────
        group.MapOperatorGet("/analytics/projections", async (IOperatorProjectionHealth projections, CancellationToken ct) =>
                Results.Ok(await projections.ListAsync(ct)))
            .WithName("Operator.Analytics.Projections.List")
            .WithSummary("Lag, failures and the last reconcile of each Analytics projection (names, counts and times only)")
            .Produces<IReadOnlyList<ProjectionHealthDto>>();

        group.MapOperatorGet("/analytics/usage", async (HttpContext http, IOperatorUsageTotals usage, CancellationToken ct) =>
            {
                http.Response.Headers.CacheControl = "no-store";
                return Results.Ok(await usage.ReadAsync(ct));
            })
            .WithName("Operator.Analytics.Usage")
            .WithSummary("Weekly usage totals across tenants; a week and metric with fewer than 5 tenants is left out; every read is audited")
            .Produces<IReadOnlyList<UsageTotalDto>>();

        // ── Automation ──────────────────────────────────────
        group.MapOperatorGet("/automation/health", async (IOperatorAutomationHealth automation, CancellationToken ct) =>
                Results.Ok(await automation.GetAsync(ct)))
            .WithName("Operator.Automation.Health")
            .WithSummary("The Automation queue, the failures of the last 24 hours by class and the rules the platform stopped (codes, counts and ages only)")
            .Produces<AutomationHealthDto>();

        // ── Identity security ───────────────────────────────
        group.MapOperatorGet("/identity/security-events", async (
                Guid? userId, string? kind, DateTimeOffset? before, Guid? beforeId, int? take,
                HttpContext http, IOperatorIdentitySecurityEvents events, CancellationToken ct) =>
            {
                http.Response.Headers.CacheControl = "no-store";
                return Results.Ok(await events.ListAsync(userId, kind, before, beforeId, take ?? 50, ct));
            })
            .WithName("Operator.Identity.SecurityEvents")
            .WithSummary("Identity security changes, newest first, by person and kind; never a secret; every read is audited")
            .Produces<IReadOnlyList<OperatorIdentitySecurityEventDto>>();

        // ── Audit ───────────────────────────────────────────
        group.MapOperatorGet("/audit", async (Guid? accountId, int? take, OperatorAuditReader audit, CancellationToken ct) =>
                Results.Ok(await audit.ListAsync(accountId, take ?? 50, ct)))
            .WithName("Operator.Audit.List").WithSummary("What operators changed, newest first")
            .Produces<IReadOnlyList<OperatorAuditEntryDto>>();

        return app;
    }

    private static async Task<IResult> SignInAsync(OperatorSignInRequest request, OperatorSignInService signIn, CancellationToken ct) =>
        Results.Ok(await signIn.SignInAsync(request.Email, request.Password, ct));
}
