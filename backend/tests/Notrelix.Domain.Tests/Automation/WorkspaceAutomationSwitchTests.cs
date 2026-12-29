using FluentAssertions;
using Notrelix.Domain.Automation.Switch;

namespace Notrelix.Domain.Tests.Automation;

public class WorkspaceAutomationSwitchTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 14, 8, 0, 0, TimeSpan.Zero);
    private static readonly Guid Admin = Guid.NewGuid();

    private static WorkspaceAutomationSwitch Paused() =>
        WorkspaceAutomationSwitch.Pause(Guid.NewGuid(), Guid.NewGuid(), Admin, T0);

    [Fact]
    public void FirstPause_CreatesAPausedSwitch_WithWhoAndWhen()
    {
        var created = Paused();

        created.IsPaused.Should().BeTrue();
        created.PausedAt.Should().Be(T0);
        created.PausedBy.Should().Be(Admin);
        created.Version.Should().Be(1);
    }

    [Fact]
    public void PausingTwice_IsANoOp_AndKeepsTheVersion()
    {
        var created = Paused();

        created.Pause(Guid.NewGuid(), T0.AddHours(1)).Should().BeFalse();

        created.Version.Should().Be(1);
        created.PausedBy.Should().Be(Admin, "the first pause is the one that counts");
        created.PausedAt.Should().Be(T0);
    }

    [Fact]
    public void Resume_ThenPauseAgain_MovesTheVersionEachTime()
    {
        var created = Paused();

        created.Resume(Admin, T0.AddHours(1)).Should().BeTrue();
        created.IsPaused.Should().BeFalse();
        created.PausedAt.Should().BeNull();
        created.PausedBy.Should().BeNull();
        created.Version.Should().Be(2);

        created.Resume(Admin, T0.AddHours(2)).Should().BeFalse("resuming a running workspace changes nothing");
        created.Version.Should().Be(2);

        created.Pause(Admin, T0.AddHours(3)).Should().BeTrue();
        created.Version.Should().Be(3);
    }
}
