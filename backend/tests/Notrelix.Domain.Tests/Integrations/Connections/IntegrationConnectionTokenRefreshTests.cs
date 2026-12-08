using FluentAssertions;
using Notrelix.Domain.Integrations.Connections;

namespace Notrelix.Domain.Tests.Integrations.Connections;

public class IntegrationConnectionTokenRefreshTests
{
    private static readonly Guid AccountId = Guid.NewGuid();
    private static readonly Guid WorkspaceId = Guid.NewGuid();
    private static readonly Guid Actor = Guid.NewGuid();
    private static readonly DateTimeOffset Now = new(2026, 12, 8, 9, 0, 0, TimeSpan.Zero);

    private static IntegrationConnection Google() =>
        IntegrationConnection.Create(AccountId, WorkspaceId, IntegrationProvider.Google, Actor, Now, "account-1", expiresAt: Now.AddHours(1));

    [Fact]
    public void RotateAccessToken_StoresTheNewVersionAndItsExpiry()
    {
        var connection = Google();

        connection.RotateAccessToken("2", SecretRef.Create("blob-2"), Now.AddHours(2), null, Now.AddMinutes(55));

        connection.CurrentSecretVersion.Should().Be("2");
        connection.ExpiresAt.Should().Be(Now.AddHours(2));
        connection.RefreshLeaseUntil.Should().BeNull("the renewal that stored this version is over");
    }

    [Fact]
    public void RotateSecret_KeepsTheExpiry_ForTheCallersThatOnlyRotate()
    {
        var connection = Google();

        connection.RotateSecret("2", SecretRef.Create("blob-2"), Actor, Now.AddMinutes(1));

        connection.ExpiresAt.Should().Be(Now.AddHours(1));
    }

    [Fact]
    public void ClaimForRefresh_IsAWriteThatTheSecondClaimantCannotMakeTwice()
    {
        var connection = Google();
        var version = connection.Version;

        connection.ClaimForRefresh(Now.AddMinutes(5));

        connection.Version.Should().BeGreaterThan(version, "the row version moves, so a second claimant that read the old one loses its save");
        connection.RefreshLeaseUntil.Should().Be(Now.AddMinutes(5));
    }

    [Fact]
    public void ClaimForRefresh_DropsSubSecondPrecision_SoTheClaimReadsBackEqual()
    {
        var connection = Google();

        connection.ClaimForRefresh(Now.AddMinutes(5).AddTicks(1234567));

        connection.RefreshLeaseUntil.Should().Be(Now.AddMinutes(5));
    }

    [Fact]
    public void ReleaseRefreshClaim_RecordsTheNextAttemptForATransientFailure()
    {
        var connection = Google();
        connection.ClaimForRefresh(Now.AddMinutes(5));

        connection.ReleaseRefreshClaim(Now.AddMinutes(5));

        connection.RefreshLeaseUntil.Should().Be(Now.AddMinutes(5));
        connection.Status.Should().Be(IntegrationConnectionStatus.Active, "a transient failure does not change the connection");
        connection.ExpiresAt.Should().Be(Now.AddHours(1));
    }

    [Fact]
    public void MarkExpired_WithoutAMember_EndsTheGrantAndClaimsNothing()
    {
        var connection = Google();
        connection.ClaimForRefresh(Now.AddMinutes(5));

        connection.MarkExpired(null, Now);

        connection.Status.Should().Be(IntegrationConnectionStatus.Expired);
        connection.RefreshLeaseUntil.Should().BeNull();
    }
}
