using Notrelix.Application.EventMappers.Billing;
using Notrelix.Application.Events.Billing;
using Notrelix.Domain.Billing.Entitlements.Events;
using Notrelix.Domain.Billing.Payments.Events;

namespace Notrelix.Application.Tests.Features.Billing;

public sealed class BillingFactEventMapperTests
{
    private static readonly DateTimeOffset At = new(2027, 1, 1, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public void AnExpiredGrant_AndAPaidInvoice_EachPublishOneFactOfTheAccount()
    {
        var account = Guid.NewGuid();
        var mapper = new BillingFactEventMapper();

        var grant = mapper.Map(new EntitlementExpiredDomainEvent(account, null, Guid.NewGuid(), "AUTOMATION_RULE", At));
        var invoice = mapper.Map(new InvoicePaidDomainEvent(account, Guid.NewGuid(), null, At));

        var changed = grant.Should().ContainSingle().Which.IntegrationEvent.Should().BeOfType<BillingEntitlementChangedV1>().Subject;
        changed.Change.Should().Be("expired");
        changed.AccountId.Should().Be(account);
        invoice.Should().ContainSingle().Which.IntegrationEvent.Should().BeOfType<BillingInvoiceChangedV1>().Which.Change.Should().Be("paid");
    }
}
