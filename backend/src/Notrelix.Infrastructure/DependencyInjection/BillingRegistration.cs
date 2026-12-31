using Notrelix.Infrastructure.Billing.InvoiceProfiles;
using Notrelix.Application.Features.Billing.InvoiceProfiles;
using Notrelix.Application.Features.Billing.Events;
using Notrelix.Application.Features.Billing.Lifecycle;
using Notrelix.Application.Features.Billing.Trials;
using Notrelix.Infrastructure.Billing.Trials;
using Notrelix.Application.Features.Billing.Plans;
using Notrelix.Application.Features.Billing.Abstractions;
using Notrelix.Application.Features.Billing.Public.Subscription;
using Notrelix.Application.Features.Billing.Subscriptions;
using Notrelix.Application.Features.Billing.Subscriptions.Services;
using Notrelix.Application.Features.Billing.Operations;
using Notrelix.Application.Features.Billing.PaymentMethods;
using Notrelix.Application.Features.Billing.Provider;
using Notrelix.Application.Features.Billing.Webhooks;
using Notrelix.Infrastructure.Billing;
using Notrelix.Infrastructure.BackgroundJobs;
using Notrelix.Infrastructure.Billing.Operations;
using Notrelix.Infrastructure.Billing.PaymentMethods;
using Notrelix.Infrastructure.Billing.Provisioning;
using Notrelix.Infrastructure.Billing.Sales;
using Notrelix.Infrastructure.Billing.Stripe;
using Notrelix.Infrastructure.Billing.Webhooks;

namespace Notrelix.Infrastructure;

public static class BillingRegistration
{
    public static IServiceCollection AddBilling(
        this IServiceCollection services, IConfiguration configuration, IHostEnvironment? environment = null)
    {
        var billingMode = configuration.GetValue<string>("Billing:Mode") ?? "Database";

        if (!string.Equals(billingMode, "Database", StringComparison.OrdinalIgnoreCase)
            && !string.Equals(billingMode, "DevNull", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"Unrecognized Billing:Mode '{billingMode}'. Valid values are 'Database' (default) or 'DevNull' (development/testing only).");
        }

        if (string.Equals(billingMode, "DevNull", StringComparison.OrdinalIgnoreCase))
        {
            if (environment is not null
                && !environment.IsDevelopment()
                && !environment.IsEnvironment("Testing"))
            {
                throw new InvalidOperationException(
                    "Billing:Mode is set to 'DevNull' but the current environment is not Development or Testing. " +
                    "DevNull mode bypasses subscription and feature-gate checks and must not be used in production.");
            }

            services.AddScoped<IBillingSubscriptionFacts, DevNullBillingSubscriptionFacts>();
        }
        else
        {
            services.AddScoped<IBillingSubscriptionFacts, BillingSubscriptionFactsProvider>();
        }

        services.AddScoped<Notrelix.Application.Features.Billing.Abstractions.IBillingUsageReader, BillingUsageReader>();

        // The payment provider behind its port. Stripe is always registered; without a secret key it fails closed.
        services.AddOptions<StripeBillingOptions>().BindConfiguration(StripeBillingOptions.SectionName);
        services.AddOptions<BillingPlanGraceOptions>()
            .BindConfiguration(BillingPlanGraceOptions.SectionName)
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<BillingPlanGraceOptions>, BillingPlanGraceOptionsValidator>();
        services.AddHttpClient(StripeBillingProvider.HttpClientName, client =>
        {
            client.BaseAddress = StripeBillingProvider.BaseAddress;
            client.Timeout = StripeBillingProvider.RequestTimeout;
        });
        services.AddScoped<IBillingProvider, StripeBillingProvider>();
        services.AddScoped<IBillingInvoiceProvider, StripeBillingProvider>();
        services.AddScoped<IBillingInvoiceCorrectionProvider, StripeBillingProvider>();
        services.AddScoped<IBillingSubscriptionProvider, StripeBillingProvider>();
        services.AddScoped<IBillingCustomerStore, BoundedBillingCustomerStore>();
        services.AddScoped<IBillingCustomerDetailsProvider, StripeBillingProvider>();
        services.AddScoped<IInvoiceProfileStore, BoundedInvoiceProfileStore>();
        services.AddScoped<IInvoiceProfileSyncStore, InvoiceProfileSyncStore>();
        services.AddScoped<InvoiceProfileSyncRunner>();
        services.AddScoped<ISalesRequestStore, BoundedSalesRequestStore>();
        services.AddScoped<IPaymentMethodProvider, StripePaymentMethodProvider>();
        services.AddScoped<IPaymentMethodStore, BoundedPaymentMethodStore>();
        services.AddScoped<ProviderDefaultPaymentMethod>();
        services.AddScoped<ProviderCardSync>();
        services.AddScoped<IBillingWebhookVerifier, StripeWebhookVerifier>();
        services.AddScoped<IBillingWebhookReceiptStore, BoundedBillingWebhookReceiptStore>();
        services.AddScoped<IBillingCustomerProvisioning, BillingCustomerProvisioner>();
        services.AddScoped<IBillingOperationRequestStore, BoundedBillingOperationRequestStore>();
        services.AddScoped<IBillingInvoiceOperationStore, BoundedBillingInvoiceOperationStore>();
        services.AddScoped<IBillingSubscriptionOperationStore, BoundedBillingSubscriptionOperationStore>();
        services.AddScoped<IOperatorBillingHistory, OperatorBillingHistory>();
        services.AddScoped<Notrelix.Application.Features.Billing.Usage.IOperatorBillingUsage, Notrelix.Infrastructure.Billing.OperatorBillingUsage>();
        services.AddScoped<Notrelix.Infrastructure.BackgroundJobs.BillingUsageRepairRunner>();
        services.AddScoped<IBillingOperationWorkStore, BillingOperationWorkStore>();
        services.AddScoped<BillingOperationRunner>();
        services.AddScoped<IBillingEventStore, BillingEventStore>();
        services.AddScoped<IPaymentMethodNoticeStore, PaymentMethodNoticeStore>();
        services.AddScoped<PaymentMethodNoticeRunner>();
        services.AddScoped<BillingReminderRunner>();
        services.AddScoped<BillingEventRunner>();
        services.AddScoped<IBillingLifecycleStore, BillingLifecycleStore>();
        services.AddScoped<BillingLifecycleRunner>();
        services.AddScoped<IBillingSeatQuantityStore, BillingSeatQuantityStore>();
        services.AddScoped<BillingSeatQuantityRunner>();
        services.AddScoped<IBillingReconciliationStore, BillingReconciliationStore>();
        services.AddScoped<BillingReconciliationRunner>();
        services.AddScoped<IBillingAccountClosureStore, BillingAccountClosureStore>();
        services.AddScoped<BillingAccountClosureRunner>();
        services.AddScoped<IBillingTrialStore, BoundedBillingTrialStore>();

        return services;
    }
}
