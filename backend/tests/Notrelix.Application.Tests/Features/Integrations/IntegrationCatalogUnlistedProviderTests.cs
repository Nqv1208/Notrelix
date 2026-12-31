using Notrelix.Application.Features.Integrations.Abstractions;
using Notrelix.Application.Features.Integrations.Connections;
using Notrelix.Application.Features.Integrations.Connections.Queries.StartIntegrationAuthorization;
using Notrelix.Domain.Integrations.Connections;
using Notrelix.Testing.Application.Fakes;

namespace Notrelix.Application.Tests.Features.Integrations;

/// <summary>
/// The built-in catalog is the only directory: a provider that is not in it cannot be installed (no authorization
/// address, no state), whoever asks. Third-party code never runs inside the product.
/// </summary>
public class IntegrationCatalogUnlistedProviderTests
{
    private static readonly Guid WorkspaceId = Guid.Parse("11111111-2222-3333-4444-555555555555");

    [Fact]
    public void TheCatalog_ListsOnlyTheFirstPartyProviders()
    {
        IntegrationCatalog.All.Select(e => e.Key).Should().Equal(["google-calendar", "slack", "github", "webhook"]);
    }

    [Theory]
    [InlineData("zapier")]
    [InlineData("third-party-plugin")]
    [InlineData("webhook")] // listed, but not installed through an OAuth authorization
    public async Task StartingAuthorization_ForAProviderThatIsNotAnOAuthCatalogEntry_IsRefused_AndBuildsNoAddress(string key)
    {
        var settings = new Mock<IIntegrationProviderSettings>();
        settings.Setup(s => s.IsConfigured(It.IsAny<IntegrationProvider>())).Returns(true);
        var client = new Mock<IIntegrationOAuthClient>();
        var state = new Mock<IIntegrationOAuthStateProtector>();
        var handler = new StartIntegrationAuthorizationQueryHandler(
            settings.Object, client.Object, state.Object, new FakeCurrentRequestContext().AsUser(Guid.NewGuid()),
            Mock.Of<IIntegrationDbContext>(), IntegrationBillingFacts.Allowing().Object);

        var result = await handler.Handle(new StartIntegrationAuthorizationQuery(WorkspaceId, key, "https://api.example.test"), default);

        result.Succeeded.Should().BeFalse();
        result.TypedErrors.Should().ContainSingle(e => e.Code == "integrations.provider.unknown");
        client.VerifyNoOtherCalls();
        state.VerifyNoOtherCalls();
    }
}
