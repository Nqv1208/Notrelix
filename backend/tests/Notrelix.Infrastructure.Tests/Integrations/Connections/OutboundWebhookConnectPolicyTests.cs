using System.Net;
using Notrelix.Infrastructure.Integrations.Connections;

namespace Notrelix.Infrastructure.Tests.Integrations.Connections;

/// <summary>
/// The send-time address check against a hostile resolver: whatever a name resolves to when the connection is made is
/// judged again, so a name that was public at connect time and points inward now is refused before any socket opens.
/// </summary>
public class OutboundWebhookConnectPolicyTests
{
    private static Func<string, CancellationToken, Task<IPAddress[]>> Resolves(params string[] addresses)
        => (_, _) => Task.FromResult(addresses.Select(IPAddress.Parse).ToArray());

    private static Task<IPAddress[]> Resolve(string host, bool allowPrivate, params string[] answer)
        => OutboundWebhookSender.ResolveAllowedAsync(host, allowPrivate, Resolves(answer), CancellationToken.None);

    [Theory]
    [InlineData("169.254.169.254")] // cloud metadata
    [InlineData("127.0.0.1")]
    [InlineData("10.0.0.7")]
    [InlineData("172.16.4.1")]
    [InlineData("192.168.1.10")]
    [InlineData("100.64.0.1")] // carrier-grade NAT
    [InlineData("::1")]
    [InlineData("fd00::1")]
    [InlineData("fe80::1")]
    [InlineData("::ffff:169.254.169.254")] // metadata dressed as IPv6
    [InlineData("0.0.0.0")]
    public async Task ANameThatNowResolvesInward_IsRefused_InProduction(string inward)
    {
        var act = () => Resolve("hooks.example.test", allowPrivate: false, inward);

        await act.Should().ThrowAsync<BlockedWebhookAddressException>();
    }

    [Fact]
    public async Task AnAnswerMixingPublicAndInternalAddresses_IsRefusedWhole()
    {
        var act = () => Resolve("rebind.example.test", allowPrivate: false, "93.184.216.34", "169.254.169.254");

        await act.Should().ThrowAsync<BlockedWebhookAddressException>();
    }

    [Fact]
    public async Task AnEmptyAnswer_IsRefused()
    {
        var act = () => Resolve("nowhere.example.test", allowPrivate: false);

        await act.Should().ThrowAsync<BlockedWebhookAddressException>();
    }

    [Fact]
    public async Task ALiteralMetadataAddress_IsRefused_WithoutAskingTheResolver()
    {
        var asked = false;
        var act = () => OutboundWebhookSender.ResolveAllowedAsync(
            "169.254.169.254", false, (_, _) => { asked = true; return Task.FromResult(Array.Empty<IPAddress>()); }, CancellationToken.None);

        await act.Should().ThrowAsync<BlockedWebhookAddressException>();
        asked.Should().BeFalse();
    }

    [Fact]
    public async Task APublicAnswer_IsAllowed()
    {
        (await Resolve("hooks.example.test", allowPrivate: false, "93.184.216.34", "2606:2800:220:1:248:1893:25c8:1946"))
            .Should().HaveCount(2);
    }

    [Fact]
    public async Task TheDevelopmentOverride_AllowsPrivateButNeverMetadata()
    {
        (await Resolve("dev.example.test", allowPrivate: true, "10.0.0.7")).Should().ContainSingle();

        var act = () => Resolve("dev.example.test", allowPrivate: true, "169.254.169.254");
        await act.Should().ThrowAsync<BlockedWebhookAddressException>();
    }
}
