using Notrelix.Domain.Governance.Permissions;
using Notrelix.Infrastructure.Auditing;

namespace Notrelix.Infrastructure.Tests.Auditing;

public sealed class DeniedAttemptRateLimiterTests
{
    private static readonly string Action = nameof(PermissionAction.ManageApiTokens);

    private static (DeniedAttemptRateLimiter Limiter, Func<DateTimeOffset> Clock, Action<TimeSpan> Advance) Create(
        int perWorkspace, int global)
    {
        var now = new DateTimeOffset(2026, 12, 9, 12, 0, 0, TimeSpan.Zero);
        Func<DateTimeOffset> clock = () => now;
        var limiter = new DeniedAttemptRateLimiter(clock, perWorkspace, global);
        return (limiter, clock, delta => now = now.Add(delta));
    }

    [Fact]
    public void WorkspaceAtItsCap_DoesNotBlockAnotherWorkspace()
    {
        var (limiter, _, _) = Create(perWorkspace: 2, global: 100);
        var workspaceA = Guid.NewGuid();
        var workspaceB = Guid.NewGuid();
        for (var i = 0; i < 5; i++)
        {
            limiter.TryAcquire(workspaceA, Guid.NewGuid(), Action, out _);
        }

        var admitted = limiter.TryAcquire(workspaceB, Guid.NewGuid(), Action, out var suppressed);

        admitted.Should().BeTrue("another workspace's budget is its own");
        suppressed.Should().Be(0);
        limiter.TrackedKeysIn(workspaceA).Should().Be(2);
        limiter.TrackedKeysIn(workspaceB).Should().Be(1);
    }

    [Fact]
    public void AtTheCap_TheLeastRecentlyRecordedKeyIsEvicted_AndTheNewKeyIsAdmitted()
    {
        var (limiter, _, advance) = Create(perWorkspace: 2, global: 100);
        var workspace = Guid.NewGuid();
        var oldest = Guid.NewGuid();
        var second = Guid.NewGuid();
        var newcomer = Guid.NewGuid();
        limiter.TryAcquire(workspace, oldest, Action, out _);
        advance(TimeSpan.FromSeconds(1));
        limiter.TryAcquire(workspace, second, Action, out _);
        advance(TimeSpan.FromSeconds(1));

        var admitted = limiter.TryAcquire(workspace, newcomer, Action, out _);

        admitted.Should().BeTrue("a new denial is never dropped for lack of room");
        limiter.TrackedKeysIn(workspace).Should().Be(2);
        // The evicted key is new again, so its next denial is written rather than treated as a repeat.
        limiter.TryAcquire(workspace, oldest, Action, out _).Should().BeTrue();
    }

    [Fact]
    public void SuppressedRepeats_AppearInTheNextRowForTheKey()
    {
        var (limiter, _, advance) = Create(perWorkspace: 10, global: 100);
        var workspace = Guid.NewGuid();
        var actor = Guid.NewGuid();

        limiter.TryAcquire(workspace, actor, Action, out var first).Should().BeTrue();
        first.Should().Be(0);
        for (var i = 0; i < 3; i++)
        {
            advance(TimeSpan.FromSeconds(30));
            limiter.TryAcquire(workspace, actor, Action, out _).Should().BeFalse();
        }

        advance(TimeSpan.FromMinutes(5));
        var written = limiter.TryAcquire(workspace, actor, Action, out var suppressed);

        written.Should().BeTrue();
        suppressed.Should().Be(3, "the three refused repeats are carried into the next row");
    }

    [Fact]
    public void Memory_StaysUnderTheGlobalCap_UnderAFloodAcrossWorkspaces()
    {
        var (limiter, _, _) = Create(perWorkspace: 5, global: 20);
        var workspaces = Enumerable.Range(0, 3).Select(_ => Guid.NewGuid()).ToArray();

        for (var i = 0; i < 1000; i++)
        {
            limiter.TryAcquire(workspaces[i % workspaces.Length], Guid.NewGuid(), Action, out _);
        }

        limiter.TrackedKeys.Should().BeLessThanOrEqualTo(20);
        foreach (var workspace in workspaces)
        {
            limiter.TrackedKeysIn(workspace).Should().BeLessThanOrEqualTo(5);
        }
    }
}
