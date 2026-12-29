using FluentAssertions;
using Notrelix.Domain.Analytics.Snapshots;

namespace Notrelix.Domain.Tests.Analytics;

public class ReportingSnapshotTests
{
    private static ReportSnapshotPayload ValidPayload() =>
        ReportSnapshotPayload.CreateV1("BoardSummary", JsonValue.Create("""{"total":42}"""));

    private static ReportSnapshotLineage Lineage(DateTimeOffset? cutoff = null) =>
        ReportSnapshotLineage.Create(Guid.NewGuid(), "items-by-status", 1, cutoff ?? DateTimeOffset.UtcNow.AddMinutes(-5));

    [Fact]
    public void Capture_ShouldSetAllProperties()
    {
        var accountId = Guid.NewGuid();
        var workspaceId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        var payload = ValidPayload();

        var snapshot = ReportingSnapshot.Capture(accountId, workspaceId, payload, Lineage(now), now);

        snapshot.AccountId.Should().Be(accountId);
        snapshot.WorkspaceId.Should().Be(workspaceId);
        snapshot.ReportType.Should().Be("BoardSummary");
        snapshot.SchemaVersion.Should().Be(1);
        snapshot.Data.Should().Be(payload.Data);
        snapshot.Payload.Should().Be(payload);
        snapshot.CapturedAt.Should().Be(now);
    }

    [Fact]
    public void Capture_WithVersionedPayload_ShouldRetainSchemaVersion()
    {
        var payload = ReportSnapshotPayload.Create("BoardSummary", 2, JsonValue.Create("""{"total":42}"""));
        var snapshot = ReportingSnapshot.Capture(Guid.NewGuid(), Guid.NewGuid(), payload, Lineage(), DateTimeOffset.UtcNow);

        snapshot.SchemaVersion.Should().Be(2);
        snapshot.Payload.Should().Be(payload);
        snapshot.Payload.SchemaVersion.Should().Be(2);
    }

    [Fact]
    public void Capture_ShouldExposePayload()
    {
        var payload = ValidPayload();
        var snapshot = ReportingSnapshot.Capture(Guid.NewGuid(), Guid.NewGuid(), payload, Lineage(), DateTimeOffset.UtcNow);

        snapshot.Payload.Should().Be(payload);
        snapshot.ReportType.Should().Be(payload.ReportType);
        snapshot.Data.Should().Be(payload.Data);
    }

    [Fact]
    public void Snapshot_ShouldBeImmutable()
    {
        var snapshot = ReportingSnapshot.Capture(Guid.NewGuid(), Guid.NewGuid(), ValidPayload(), Lineage(), DateTimeOffset.UtcNow);

        var mutableProperties = typeof(ReportingSnapshot)
            .GetProperties()
            .Where(p => p.SetMethod?.IsPublic == true)
            .Select(p => p.Name)
            .ToList();

        mutableProperties.Should().BeEmpty(
            "ReportingSnapshot is append-only and must not expose public setters.");
    }

    [Fact]
    public void Capture_WithEmptyWorkspaceId_ShouldThrow()
    {
        var act = () => ReportingSnapshot.Capture(Guid.NewGuid(), Guid.Empty, ValidPayload(),
            Lineage(), DateTimeOffset.UtcNow);

        act.Should().Throw<BusinessRuleException>();
    }

    [Fact]
    public void Capture_WithEmptyAccountId_ShouldThrow()
    {
        var act = () => ReportingSnapshot.Capture(Guid.Empty, Guid.NewGuid(), ValidPayload(),
            Lineage(), DateTimeOffset.UtcNow);

        act.Should().Throw<BusinessRuleException>();
    }

    [Fact]
    public void Capture_WithNullPayload_ShouldThrow()
    {
        var act = () => ReportingSnapshot.Capture(Guid.NewGuid(), Guid.NewGuid(), null!,
            Lineage(), DateTimeOffset.UtcNow);

        act.Should().Throw<BusinessRuleException>();
    }

    [Fact]
    public void Capture_WithDefaultCapturedAt_ShouldThrow()
    {
        var act = () => ReportingSnapshot.Capture(Guid.NewGuid(), Guid.NewGuid(), ValidPayload(), Lineage(), default);

        act.Should().Throw<BusinessRuleException>()
            .WithMessage("*CapturedAt*default*");
    }

    [Fact]
    public void Capture_ShouldRecordLineage()
    {
        var subject = Guid.NewGuid();
        var cutoff = new DateTimeOffset(2026, 12, 13, 6, 0, 0, TimeSpan.Zero);
        var lineage = ReportSnapshotLineage.Create(subject, "overdue-items", 2, cutoff);

        var snapshot = ReportingSnapshot.Capture(Guid.NewGuid(), Guid.NewGuid(), ValidPayload(), lineage, cutoff.AddMinutes(3));

        snapshot.SubjectId.Should().Be(subject);
        snapshot.MetricId.Should().Be("overdue-items");
        snapshot.MetricVersion.Should().Be(2);
        snapshot.SourceCutoff.Should().Be(cutoff);
    }

    [Fact]
    public void Capture_WithNullLineage_ShouldThrow()
    {
        var act = () => ReportingSnapshot.Capture(Guid.NewGuid(), Guid.NewGuid(), ValidPayload(), null!, DateTimeOffset.UtcNow);

        act.Should().Throw<BusinessRuleException>();
    }

    [Fact]
    public void Capture_WithSourceCutAfterCapture_ShouldThrow()
    {
        var capturedAt = DateTimeOffset.UtcNow;

        var act = () => ReportingSnapshot.Capture(
            Guid.NewGuid(), Guid.NewGuid(), ValidPayload(), Lineage(capturedAt.AddMinutes(1)), capturedAt);

        act.Should().Throw<BusinessRuleException>().WithMessage("*cut after*");
    }

    [Theory]
    [InlineData("00000000-0000-0000-0000-000000000000", "items-by-status", 1, true)]
    [InlineData("0196a1b2-0000-7000-8000-000000000001", " ", 1, true)]
    [InlineData("0196a1b2-0000-7000-8000-000000000001", "items-by-status", 0, true)]
    [InlineData("0196a1b2-0000-7000-8000-000000000001", "items-by-status", 1, false)]
    public void Lineage_NeedsEverythingItNames(string subject, string metric, int version, bool hasCutoff)
    {
        var cutoff = hasCutoff ? DateTimeOffset.UtcNow : default;

        var act = () => ReportSnapshotLineage.Create(Guid.Parse(subject), metric, version, cutoff);

        act.Should().Throw<BusinessRuleException>();
    }
}
