namespace Notrelix.Application.Features.Billing.PaymentMethods.Commands.SetDefaultPaymentMethod;

/// <summary>The request body of a default change: the version of the card the person saw, when they send one.</summary>
public sealed record SetDefaultPaymentMethodBody(long? ExpectedVersion);
