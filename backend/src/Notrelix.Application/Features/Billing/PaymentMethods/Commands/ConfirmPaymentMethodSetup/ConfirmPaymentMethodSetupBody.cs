namespace Notrelix.Application.Features.Billing.PaymentMethods.Commands.ConfirmPaymentMethodSetup;

/// <summary>The request body of the confirmation: the setup the provider's page returned.</summary>
public sealed record ConfirmPaymentMethodSetupBody(string? SetupId);
