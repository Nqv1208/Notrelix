using Microsoft.EntityFrameworkCore;
using Notrelix.Application.Features.Integrations.Abstractions;
using Notrelix.Application.Features.Integrations.Connections;
using Notrelix.Application.Features.Integrations.Connections.Queries.ListIntegrations;
using Notrelix.Application.Features.Integrations.Connections.Queries.StartIntegrationAuthorization;
using Notrelix.Domain.Integrations.Connections;
using Notrelix.Testing.Application.Fakes;

namespace Notrelix.Application.Tests.Features.Integrations;

/// <summary>
/// The catalog announces OneDrive and SharePoint, Teams and Power BI as coming soon: each card is listed, is never configured,
/// and cannot start an authorization or be reached through the OAuth flow, because no adapter exists.
/// </summary>
public class IntegrationCatalogComingSoonTests
{
    private static readonly Guid WorkspaceId = Guid.Parse("11111111-2222-3333-4444-555555555555");

    private static readonly string[] Planned = ["microsoft-onedrive-sharepoint", "microsoft-teams", "power-bi"];

    public static IEnumerable<object[]> Keys => Planned.Select(key => new object[] { key });

    [Fact]
    public async Task TheList_CarriesTheThreePlannedProviders_AsComingSoon_AndNeverConfigured()
    {
        using var context = new TestIntegrationDbContext(new DbContextOptionsBuilder<TestIntegrationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var settings = new Mock<IIntegrationProviderSettings>();
        settings.Setup(s => s.IsConfigured(It.IsAny<IntegrationProvider>())).Returns(true);

        var list = await new ListIntegrationsQueryHandler(context, settings.Object, IntegrationBillingFacts.Allowing().Object, Mock.Of<ICurrentRequestContext>())
            .Handle(new ListIntegrationsQuery(WorkspaceId), default);

        var planned = list.Data!.Catalog.Where(c => c.ComingSoon).ToList();
        planned.Select(c => c.Provider).Should().BeEquivalentTo(Planned);
        planned.Should().OnlyContain(c => !c.Configured, "a provider with no adapter is never configured");
        list.Data.Catalog.Where(c => !c.ComingSoon).Select(c => c.Provider)
            .Should().Equal(["google-calendar", "slack", "github", "webhook"], "the providers that exist are unchanged");
    }

    [Theory]
    [MemberData(nameof(Keys))]
    public async Task StartingAuthorization_ForAPlannedProvider_IsRefused_AndBuildsNoAddress(string key)
    {
        using var context = new TestIntegrationDbContext(new DbContextOptionsBuilder<TestIntegrationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var settings = new Mock<IIntegrationProviderSettings>();
        settings.Setup(s => s.IsConfigured(It.IsAny<IntegrationProvider>())).Returns(true);
        var client = new Mock<IIntegrationOAuthClient>();
        var state = new Mock<IIntegrationOAuthStateProtector>();
        var handler = new StartIntegrationAuthorizationQueryHandler(
            settings.Object, client.Object, state.Object, new FakeCurrentRequestContext().AsUser(Guid.NewGuid()),
            context, IntegrationBillingFacts.Allowing().Object);

        var result = await handler.Handle(new StartIntegrationAuthorizationQuery(WorkspaceId, key, "https://api.example.test"), default);

        result.Succeeded.Should().BeFalse();
        result.TypedErrors.Should().ContainSingle(e => e.Code == "integrations.provider.coming-soon");
        client.VerifyNoOtherCalls();
        state.VerifyNoOtherCalls();
    }

    [Fact]
    public void ThePlannedProviders_AreNotInTheConnectableCatalog()
    {
        IntegrationCatalog.All.Select(e => e.Key).Should().NotIntersectWith(IntegrationCatalog.ComingSoon);
        IntegrationCatalog.Find("power-bi").Should().BeNull();
    }
}
