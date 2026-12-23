using Notrelix.Application.Features.Billing.Events;
using Notrelix.Domain.Billing.BillingEvents;
using Notrelix.Domain.Billing.Payments;

namespace Notrelix.Application.Tests.Features.Billing.Events;

public class ProviderInvoiceFactsTests
{
    private static string Event(string invoice) =>
        "{\"id\":\"evt_1\",\"type\":\"invoice.paid\",\"created\":1800000100,\"data\":{\"object\":" + invoice + "}}";

    private const string Full = """
        {"object":"invoice","id":"in_1","number":"NTX-0001","currency":"usd","customer":"cus_1","status":"paid","created":1799999000,
         "attempt_count":2,"due_date":1800604800,"customer_name":"Lumen Co","customer_email":"billing@lumen.test",
         "customer_address":{"line1":"1 Secret Street"},"customer_tax_ids":[{"type":"eu_vat","value":"DE123456789"}],
         "subtotal":12000,"subtotal_excluding_tax":10000,"total":10800,"amount_due":10300,
         "total_discount_amounts":[{"amount":1000,"discount":"di_1"}],"total_taxes":[{"amount":700},{"amount":300}],
         "status_transitions":{"finalized_at":1799999500,"paid_at":1800000090},
         "parent":{"subscription_details":{"subscription":"sub_1"}},
         "lines":{"has_more":true,"data":[
           {"amount":-1250,"description":"Unused time on Pro","quantity":null,"period":{"start":1800000000,"end":1802592000}},
           {"amount":11250,"description":"3 x Pro","quantity":3,"pricing":{"unit_amount_decimal":"3750.5"},"period":{"start":1800000000,"end":1802592000}}]}}
        """;

    [Fact]
    public void AnIssuedInvoice_IsReadWhole_InMajorUnits()
    {
        var facts = ProviderEventFacts.Parse(Event(Full));
        var invoice = facts.Invoice!;

        facts.SubscriptionId.Should().Be("sub_1");
        invoice.Issued.Should().BeEquivalentTo(new IssuedInvoiceFacts(
            "in_1", "NTX-0001", Money.Create(108m, "USD"), 103m, 100m, 10m, 10m,
            DateTimeOffset.FromUnixTimeSeconds(1799999500), DateTimeOffset.FromUnixTimeSeconds(1800604800), "Lumen Co", "DE123456789",
            [
                new IssuedInvoiceLine("Unused time on Pro", null, null, -12.5m, DateTimeOffset.FromUnixTimeSeconds(1800000000), DateTimeOffset.FromUnixTimeSeconds(1802592000)),
                new IssuedInvoiceLine("3 x Pro", 3, 37.505m, 112.5m, DateTimeOffset.FromUnixTimeSeconds(1800000000), DateTimeOffset.FromUnixTimeSeconds(1802592000)),
            ], true));
        invoice.PaymentAttempts.Should().Be(2);
        invoice.PaidAt.Should().Be(DateTimeOffset.FromUnixTimeSeconds(1800000090));
    }

    [Theory]
    [InlineData("vnd", 2664719, 2664719)]
    [InlineData("usd", 2664719, 26647.19)]
    [InlineData("ugx", 500, 5)]
    [InlineData("kwd", 1500, 1.5)]
    public void TheSmallestUnit_FollowsTheCurrency(string currency, long minor, decimal major)
    {
        var json = $$"""{"object":"invoice","id":"in_1","number":"N1","currency":"{{currency}}","status":"open","created":1800000000,"total":{{minor}},"subtotal":{{minor}} }""";

        ProviderEventFacts.Parse(Event(json)).Invoice!.Issued.Total.Amount.Should().Be(major);
    }

    [Fact]
    public void TaxThatIsNotReported_IsNull_AndNeverComputed()
    {
        const string without = """{"object":"invoice","id":"in_1","number":"N1","currency":"vnd","status":"open","created":1800000000,"total":100,"subtotal":100,"total_taxes":[]}""";
        const string zero = """{"object":"invoice","id":"in_1","number":"N1","currency":"vnd","status":"open","created":1800000000,"total":100,"subtotal":100,"total_taxes":[{"amount":0}]}""";

        ProviderEventFacts.Parse(Event(without)).Invoice!.Issued.Tax.Should().BeNull();
        ProviderEventFacts.Parse(Event(zero)).Invoice!.Issued.Tax.Should().Be(0m);
    }

    [Theory]
    [InlineData("""{"object":"invoice","id":"in_1","customer":"cus_1"}""")]
    [InlineData("""{"object":"invoice","id":"in_1","number":null,"currency":"vnd","status":"draft","created":1800000000,"total":1,"subtotal":1}""")]
    [InlineData("""{"object":"subscription","id":"sub_1","number":"N1","currency":"vnd","created":1800000000,"total":1,"subtotal":1}""")]
    public void ADeliveryWithoutAnIssuedInvoice_CarriesNone(string json) =>
        ProviderEventFacts.Parse(Event(json)).Invoice.Should().BeNull();

    [Theory]
    [InlineData(BillingEventType.InvoicePaid, "open", InvoiceStatus.Paid)]
    [InlineData(BillingEventType.InvoiceVoided, "void", InvoiceStatus.Void)]
    [InlineData(BillingEventType.InvoiceUncollectible, "uncollectible", InvoiceStatus.Uncollectible)]
    [InlineData(BillingEventType.InvoiceFinalized, "open", InvoiceStatus.Open)]
    [InlineData(BillingEventType.InvoiceFinalized, "paid", InvoiceStatus.Paid)]
    [InlineData(BillingEventType.InvoiceFinalized, "draft", null)]
    [InlineData(BillingEventType.InvoicePaymentFailed, "open", InvoiceStatus.Open)]
    [InlineData(BillingEventType.InvoicePaymentFailed, "something_new", null)]
    public void TheStateComesFromTheEvent_OrFromTheInvoiceItCarries(BillingEventType type, string status, InvoiceStatus? expected)
    {
        var json = $$"""{"object":"invoice","id":"in_1","number":"N1","currency":"vnd","status":"{{status}}","created":1800000000,"total":1,"subtotal":1}""";

        ProviderEventFacts.Parse(Event(json)).Invoice!.StatusFor(type).Should().Be(expected);
    }
}
