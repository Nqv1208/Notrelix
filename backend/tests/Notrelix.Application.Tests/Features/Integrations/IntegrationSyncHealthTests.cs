using Notrelix.Application.Features.Integrations.Connections;
using Notrelix.Domain.Integrations.Connections;

namespace Notrelix.Application.Tests.Features.Integrations;

public class IntegrationSyncHealthTests
{
    [Fact]
    public void TheSetIsClosedAndExactlyTheProductValues()
    {
        IntegrationSyncHealth.All.Should().Equal(
            "idle", "syncing", "degraded", "rate-limited", "failed", "reauthorization-required", "resync-required");
    }

    private static IntegrationConnection Webhook()
        => IntegrationConnection.Create(
            Guid.NewGuid(), Guid.NewGuid(), IntegrationProvider.Webhook, Guid.NewGuid(), Now, targetUrl: "https://hooks.example.test/a");

    private static readonly DateTimeOffset Now = new(2026, 12, 6, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Health_FollowsTheStoredState()
    {
        var paused = Webhook();
        paused.Pause(Guid.NewGuid(), Now);
        var error = Webhook();
        error.MarkError("grant withdrawn", Guid.NewGuid(), Now);
        var expired = Webhook();
        expired.MarkExpired(Guid.NewGuid(), Now);

        IntegrationSyncHealth.Of(Webhook()).Should().Be("idle");
        IntegrationSyncHealth.Of(paused).Should().Be("idle");
        IntegrationSyncHealth.Of(error).Should().Be("failed");
        IntegrationSyncHealth.Of(expired).Should().Be("reauthorization-required");
    }

    [Fact]
    public void AFailedDelivery_GivesActiveStatusAndFailedHealth_AndALaterSuccessGivesActiveAndIdle()
    {
        var connection = Webhook();

        connection.RecordFailure("HTTP 500", Now);
        var failed = IntegrationConnectionMapper.ToDto(connection);
        failed.Status.Should().Be("active");
        failed.SyncHealth.Should().Be("failed");
        failed.LastError.Should().Be("HTTP 500");

        connection.RecordSuccess(Now.AddMinutes(1));
        var healthy = IntegrationConnectionMapper.ToDto(connection);
        healthy.Status.Should().Be("active");
        healthy.SyncHealth.Should().Be("idle");
    }

    [Fact]
    public void AnExpiredGrant_StillGivesErrorStatusAndReauthorizationHealth_EvenAfterAFailedDelivery()
    {
        var connection = Webhook();
        connection.MarkExpired(Guid.NewGuid(), Now);
        connection.RecordFailure("HTTP 401", Now.AddMinutes(1));

        var dto = IntegrationConnectionMapper.ToDto(connection);

        dto.Status.Should().Be("error");
        dto.SyncHealth.Should().Be("reauthorization-required");
    }

    [Fact]
    public void AFailedPausedConnection_StaysPaused_WithFailedHealth()
    {
        var connection = Webhook();
        connection.Pause(Guid.NewGuid(), Now);
        connection.RecordFailure("HTTP 500", Now.AddMinutes(1));

        var dto = IntegrationConnectionMapper.ToDto(connection);

        dto.Status.Should().Be("paused");
        dto.SyncHealth.Should().Be("failed");
    }

    [Fact]
    public void EveryHealth_IsAValueOfTheClosedSet()
    {
        var error = Webhook();
        error.MarkError("grant withdrawn", Guid.NewGuid(), Now);
        var failed = Webhook();
        failed.RecordFailure("HTTP 500", Now);
        foreach (var connection in new[] { Webhook(), error, failed })
        {
            IntegrationSyncHealth.All.Should().Contain(IntegrationSyncHealth.Of(connection));
        }
    }

    [Fact]
    public void Dto_OfAHealthyConnection_IsIdle()
    {
        var connection = IntegrationConnection.Create(
            Guid.NewGuid(), Guid.NewGuid(), IntegrationProvider.Webhook, Guid.NewGuid(), DateTimeOffset.UtcNow, targetUrl: "https://hooks.example.test/a");

        IntegrationConnectionMapper.ToDto(connection).SyncHealth.Should().Be("idle");
    }
}
