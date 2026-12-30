using Notrelix.Application.Features.Billing.Events;
using Notrelix.Application.Features.Billing.Webhooks;
using Notrelix.Domain.Billing.BillingEvents;

namespace Notrelix.Application.Tests.Features.Billing.Webhooks;

public class BillingReceiptPayloadTests
{
    private const string Detached = """
        {"id":"evt_1","type":"payment_method.detached","created":1800000000,"data":{
          "object":{"id":"pm_1","object":"payment_method","customer":null,
            "billing_details":{"name":"Lan Nguyen","email":"lan@example.com","address":{"line1":"1 Street"}},
            "card":{"brand":"visa","last4":"4821","exp_month":8,"exp_year":2028,"fingerprint":"abc"}},
          "previous_attributes":{"customer":"cus_1"}}}
        """;

    [Theory]
    [InlineData("payment_method.attached")]
    [InlineData("payment_method.detached")]
    [InlineData("payment_method.updated")]
    [InlineData("payment_method.automatically_updated")]
    [InlineData("customer.updated")]
    public void CardAndCustomerEvents_AreMapped(string providerType) =>
        BillingEventTypeMap.Map(providerType).Should().Be(BillingEventType.PaymentMethodsChanged);

    [Fact]
    public void ACardEvent_KeepsOnlyItsIds_AndStillNamesTheCustomer()
    {
        var kept = BillingReceiptPayload.For(BillingEventType.PaymentMethodsChanged, Detached);

        kept.Should().NotContainAny("Lan", "lan@example.com", "Street", "4821", "fingerprint", "exp_month");
        ProviderEventFacts.Parse(kept).CustomerId.Should().Be("cus_1");
    }

    [Fact]
    public void AnExpandedCustomer_IsNotKept()
    {
        var kept = BillingReceiptPayload.For(
            BillingEventType.PaymentMethodsChanged,
            """{"id":"evt_1","type":"payment_method.attached","created":1,"data":{"object":{"id":"pm_1","object":"payment_method","customer":{"id":"cus_1","email":"lan@example.com"}}}}""");

        kept.Should().NotContain("lan@example.com");
    }

    [Fact]
    public void AnEventOfAnUnmappedType_KeepsOnlyItsIds()
    {
        var kept = BillingReceiptPayload.For(
            null,
            """{"id":"evt_1","type":"charge.succeeded","created":1,"data":{"object":{"id":"ch_1","object":"charge","customer":"cus_1","source":{"number":"4242424242424242","cvc":"123"},"billing_details":{"email":"lan@example.com"}}}}""");

        kept.Should().NotContainAny("4242", "cvc", "lan@example.com");
        kept.Should().ContainAll("evt_1", "ch_1", "cus_1");
    }

    [Theory]
    [InlineData(BillingEventType.InvoicePaid)]
    [InlineData(BillingEventType.SubscriptionUpdated)]
    public void ASubscriptionOrInvoiceEvent_IsKeptAsReceived(BillingEventType type) =>
        BillingReceiptPayload.For(type, Detached).Should().Be(Detached);
}
