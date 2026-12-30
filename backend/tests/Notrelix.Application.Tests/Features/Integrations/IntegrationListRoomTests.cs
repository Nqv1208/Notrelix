using Microsoft.EntityFrameworkCore;
using Notrelix.Application.Features.Billing.Public.Facts;
using Notrelix.Application.Features.Integrations.Abstractions;
using Notrelix.Application.Features.Integrations.Connections.Queries.ListIntegrations;

namespace Notrelix.Application.Tests.Features.Integrations;

/// <summary>The list says whether the plan has room, before anyone clicks: yes, no, or unknown when Billing cannot answer.</summary>
public sealed class IntegrationListRoomTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    [InlineData(null)]
    public async Task TheList_SaysWhetherThereIsRoom(bool? available)
    {
        using var context = new TestIntegrationDbContext(new DbContextOptionsBuilder<TestIntegrationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var billing = IntegrationBillingFacts.Answering(
            available is { } room ? new BillingCapabilityFact(room, 3, room ? 0 : 3, room ? 3 : 0) : null);

        var list = await new ListIntegrationsQueryHandler(context, Mock.Of<IIntegrationProviderSettings>(), billing.Object, Mock.Of<ICurrentRequestContext>())
            .Handle(new ListIntegrationsQuery(Guid.NewGuid()), default);

        list.Data!.HasRoom.Should().Be(available);
    }
}
