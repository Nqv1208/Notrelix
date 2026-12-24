using Notrelix.Application.Features.Billing.Events;
using Notrelix.Domain.Billing.Subscriptions;

namespace Notrelix.Application.Tests.Features.Billing.Events;

public class ProviderEventFactsTests
{
    private const string SubscriptionJson = """
        {"id":"evt_1","type":"customer.subscription.updated","created":1800000000,"data":{"object":
          {"object":"subscription","id":"sub_1","customer":"cus_1","status":"past_due","cancel_at_period_end":true,
           "items":{"data":[{"current_period_start":1800000000,"current_period_end":1802592000}]}}}}
        """;

    private const string InvoiceJson = """
        {"id":"evt_2","type":"invoice.paid","created":1800000100,"data":{"object":
          {"object":"invoice","id":"in_1","customer":"cus_1","parent":{"subscription_details":{"subscription":"sub_1"}}}}}
        """;

    [Fact]
    public void Parse_SubscriptionEvent_ReadsStatusPeriodAndCancelFlagFromTheItem()
    {
        var facts = ProviderEventFacts.Parse(SubscriptionJson);

        facts.CustomerId.Should().Be("cus_1");
        facts.SubscriptionId.Should().Be("sub_1");
        facts.ProviderStatus.Should().Be("past_due");
        facts.CancelAtPeriodEnd.Should().BeTrue();
        facts.Period.Should().NotBeNull();
        facts.Period!.Value.Start.ToUnixTimeSeconds().Should().Be(1800000000);
        facts.Period!.Value.End.ToUnixTimeSeconds().Should().Be(1802592000);
    }

    [Fact]
    public void Parse_SubscriptionEvent_ReadsThePriceOfTheFirstItem_AndAnInvoiceHasNone()
    {
        const string json = """
            {"id":"evt_9","type":"customer.subscription.updated","created":1800000000,"data":{"object":
              {"object":"subscription","id":"sub_9","customer":"cus_9","status":"active","cancel_at_period_end":false,
               "items":{"data":[{"price":{"id":"price_pro_9"},"current_period_start":1800000000,"current_period_end":1802592000}]}}}}
            """;

        ProviderEventFacts.Parse(json).PriceId.Should().Be("price_pro_9");
        ProviderEventFacts.Parse(SubscriptionJson).PriceId.Should().BeNull("an item without a price names none");
        ProviderEventFacts.Parse(InvoiceJson).PriceId.Should().BeNull();
    }

    [Fact]
    public void Parse_InvoiceEvent_ReadsTheSubscriptionFromItsParent_AndHasNoPeriod()
    {
        var facts = ProviderEventFacts.Parse(InvoiceJson);

        facts.SubscriptionId.Should().Be("sub_1");
        facts.CustomerId.Should().Be("cus_1");
        facts.Period.Should().BeNull();
        facts.ProviderStatus.Should().BeNull();
    }

    [Fact]
    public void Parse_PayloadWithoutData_YieldsNoFacts()
    {
        var facts = ProviderEventFacts.Parse("{\"id\":\"evt_3\"}");

        facts.SubscriptionId.Should().BeNull();
        facts.CustomerId.Should().BeNull();
    }

    [Theory]
    [InlineData("active", SubscriptionStatus.Active)]
    [InlineData("past_due", SubscriptionStatus.PastDue)]
    [InlineData("canceled", SubscriptionStatus.Canceled)]
    [InlineData("incomplete_expired", SubscriptionStatus.Expired)]
    [InlineData("paused", null)]
    public void MapStatus_MapsKnownStatusesOnly(string providerStatus, SubscriptionStatus? expected)
    {
        ProviderEventFacts.MapStatus(providerStatus).Should().Be(expected);
    }

    [Theory]
    [InlineData("""{"data":{"object":{"object":"payment_method","id":"pm_1","customer":"cus_1"}}}""")]
    [InlineData("""{"data":{"object":{"object":"payment_method","id":"pm_1","customer":null},"previous_attributes":{"customer":"cus_1"}}}""")]
    [InlineData("""{"data":{"object":{"object":"customer","id":"cus_1"}}}""")]
    public void Parse_CardAndCustomerEvents_NameTheCustomer_AlsoAfterACardWasDetached(string json)
    {
        var facts = ProviderEventFacts.Parse(json);

        facts.CustomerId.Should().Be("cus_1");
        facts.SubscriptionId.Should().BeNull();
    }

    [Fact]
    public void Parse_SubscriptionEvent_ReadsItsOwnCard_AndOtherObjectsHaveNone()
    {
        ProviderEventFacts.Parse("""{"data":{"object":{"object":"subscription","id":"sub_1","default_payment_method":"pm_1"}}}""")
            .DefaultMethodId.Should().Be("pm_1");
        ProviderEventFacts.Parse(SubscriptionJson).DefaultMethodId.Should().BeNull();
        ProviderEventFacts.Parse("""{"data":{"object":{"object":"invoice","id":"in_1","default_payment_method":"pm_1"}}}""")
            .DefaultMethodId.Should().BeNull();
    }

    [Theory]
    [InlineData("false", "null", false)]
    [InlineData("true", "null", true)]
    [InlineData("false", "1768003200", true)]
    [InlineData("false", "1770681600", false)]
    public void Parse_ACancelDateInsideThePeriod_IsAnEndWithThePeriod(string flag, string cancelAt, bool ends)
    {
        // The period ends on 10 January 2026; the second date is a month later.
        var json = $$$"""
            {"data":{"object":{"object":"subscription","id":"sub_1","customer":"cus_1","status":"active",
              "cancel_at_period_end":{{{flag}}},"cancel_at":{{{cancelAt}}},
              "items":{"data":[{"current_period_start":1765324800,"current_period_end":1768003200}]}}
            }}
            """;

        ProviderEventFacts.Parse(json).CancelAtPeriodEnd.Should().Be(ends);
    }
}
