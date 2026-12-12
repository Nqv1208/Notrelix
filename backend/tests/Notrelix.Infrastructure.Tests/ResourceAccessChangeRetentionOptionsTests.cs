using Microsoft.Extensions.Options;
using Notrelix.Infrastructure.BackgroundJobs;

namespace Notrelix.Infrastructure.Tests;

/// <summary>The retention of the Board access-change log: defaults, validation on start and the cutoff instant.</summary>
public class ResourceAccessChangeRetentionOptionsTests
{
    private static ValidateOptionsResult Validate(ResourceAccessChangeRetentionOptions o) =>
        new ResourceAccessChangeRetentionOptionsValidator().Validate(null, o);

    [Fact]
    public void TheDefaultsKeepNinetyDaysAndAreEnabled()
    {
        var options = new ResourceAccessChangeRetentionOptions();

        options.Enabled.Should().BeTrue();
        options.Retention.Should().Be(TimeSpan.FromDays(90));
        options.BatchSize.Should().Be(1000);
        options.MaxBatchesPerRun.Should().Be(100);
        Validate(options).Succeeded.Should().BeTrue();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(29)]
    public void ARetentionBelowThirtyDaysIsRefused_SoABadConfigCannotWipeTheLog(int days)
    {
        Validate(new ResourceAccessChangeRetentionOptions { Retention = TimeSpan.FromDays(days) }).Failed.Should().BeTrue();
    }

    [Fact]
    public void ZeroOrNegativeRetentionTimeSpanIsRefusedAsWellAsTheExactMinimumAccepted()
    {
        Validate(new ResourceAccessChangeRetentionOptions { Retention = TimeSpan.Zero }).Failed.Should().BeTrue();
        Validate(new ResourceAccessChangeRetentionOptions { Retention = TimeSpan.FromDays(-90) }).Failed.Should().BeTrue();
        Validate(new ResourceAccessChangeRetentionOptions { Retention = TimeSpan.FromDays(30) }).Succeeded.Should().BeTrue();
    }

    [Fact]
    public void AnIntervalOutsideTheBoundsAndABatchOrRunCapOutsideItsRangeAreRefused()
    {
        Validate(new ResourceAccessChangeRetentionOptions { Interval = TimeSpan.FromSeconds(1) }).Failed.Should().BeTrue();
        Validate(new ResourceAccessChangeRetentionOptions { Interval = TimeSpan.FromDays(2) }).Failed.Should().BeTrue();
        Validate(new ResourceAccessChangeRetentionOptions { BatchSize = 0 }).Failed.Should().BeTrue();
        Validate(new ResourceAccessChangeRetentionOptions { BatchSize = 10_001 }).Failed.Should().BeTrue();
        Validate(new ResourceAccessChangeRetentionOptions { MaxBatchesPerRun = 0 }).Failed.Should().BeTrue();
        Validate(new ResourceAccessChangeRetentionOptions { MaxBatchesPerRun = 10_001 }).Failed.Should().BeTrue();
    }

    [Fact]
    public void TheFailureNamesTheConfigurationKey()
    {
        var result = Validate(new ResourceAccessChangeRetentionOptions { Retention = TimeSpan.Zero });

        result.Failures.Should().ContainSingle()
            .Which.Should().Contain("Governance:AccessChanges:Retention:Retention");
    }

    [Fact]
    public void TheCutoffIsTheInjectedClockMinusTheRetention()
    {
        var now = new DateTimeOffset(2026, 12, 11, 9, 30, 0, TimeSpan.Zero);
        var options = new ResourceAccessChangeRetentionOptions();

        options.CutoffAt(now).Should().Be(new DateTimeOffset(2026, 9, 12, 9, 30, 0, TimeSpan.Zero));
    }

    [Fact]
    public void ACustomRetentionMovesTheCutoffAccordingly()
    {
        var now = new DateTimeOffset(2026, 12, 11, 0, 0, 0, TimeSpan.Zero);
        var options = new ResourceAccessChangeRetentionOptions { Retention = TimeSpan.FromDays(30) };

        options.CutoffAt(now).Should().Be(new DateTimeOffset(2026, 11, 11, 0, 0, 0, TimeSpan.Zero));
    }
}
