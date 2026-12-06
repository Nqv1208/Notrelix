using FluentAssertions;
using Notrelix.Domain.Integrations.Connections;

namespace Notrelix.Domain.Tests.Integrations.Connections;

/// <summary>UC-INT-D02: each provider writes its own discriminator and current version, and a stored one this build does not know is not usable.</summary>
public class IntegrationConfigurationSchemaTests
{
    private static readonly Guid Id = Guid.NewGuid();
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;

    [Theory]
    [InlineData(IntegrationProvider.Webhook, "webhook", "https://hooks.example.test/in")]
    [InlineData(IntegrationProvider.Google, "google-calendar", null)]
    [InlineData(IntegrationProvider.Slack, "slack", null)]
    public void ANewConnection_IsWrittenWithItsProvidersDiscriminatorAndCurrentVersion(IntegrationProvider provider, string kind, string? target)
    {
        var connection = IntegrationConnection.Create(Id, Id, provider, Id, Now, targetUrl: target);

        connection.ConfigurationKind.Should().Be(kind);
        connection.ConfigurationVersion.Should().Be(IntegrationConfigurationSchema.Current(kind));
        connection.IsConfigurationUsable.Should().BeTrue();
    }

    [Theory]
    [InlineData(IntegrationProvider.Webhook, "webhook", 2, "https://hooks.example.test/in")] // a newer version
    [InlineData(IntegrationProvider.Webhook, "webhook", 0, "https://hooks.example.test/in")] // never written
    [InlineData(IntegrationProvider.Webhook, "webhook-v9", 1, "https://hooks.example.test/in")] // unknown discriminator
    [InlineData(IntegrationProvider.Webhook, null, 1, "https://hooks.example.test/in")]
    [InlineData(IntegrationProvider.Webhook, "slack", 1, "https://hooks.example.test/in")] // another provider's discriminator
    [InlineData(IntegrationProvider.Webhook, "webhook", 1, null)] // violates version 1: a webhook needs its address
    [InlineData(IntegrationProvider.Webhook, "webhook", 1, " ")]
    [InlineData(IntegrationProvider.Slack, "slack", 1, "https://hooks.example.test/in")] // violates version 1: an OAuth provider has no address
    [InlineData(IntegrationProvider.Microsoft, "microsoft", 1, null)] // a provider with no schema yet
    public void AConfigurationThisBuildDoesNotKnowOrThatBreaksItsVersion_IsNotUsable(IntegrationProvider provider, string? kind, int version, string? target)
        => IntegrationConfigurationSchema.IsUsable(provider, kind, version, target).Should().BeFalse();

    [Fact]
    public void AProviderWithoutASchema_WritesNone_AndIsNotUsable()
    {
        var connection = IntegrationConnection.Create(Id, Id, IntegrationProvider.Github, Id, Now);

        connection.ConfigurationKind.Should().BeNull();
        connection.ConfigurationVersion.Should().Be(0);
        connection.IsConfigurationUsable.Should().BeFalse();
    }
}
