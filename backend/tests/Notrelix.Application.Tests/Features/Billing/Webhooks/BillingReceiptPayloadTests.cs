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

    [Theory]
    [InlineData(BillingEventType.InvoicePaid)]
    [InlineData(null)]
    public void EveryOtherEvent_IsKeptAsReceived(BillingEventType? type) =>
        BillingReceiptPayload.For(type, Detached).Should().Be(Detached);
}
