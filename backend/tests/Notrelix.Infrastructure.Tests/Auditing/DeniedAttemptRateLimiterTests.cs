using Notrelix.Domain.Governance.Permissions;
using Notrelix.Infrastructure.Auditing;

namespace Notrelix.Infrastructure.Tests.Auditing;

public sealed class DeniedAttemptRateLimiterTests
{
    private static readonly string Action = nameof(PermissionAction.ManageApiTokens);

    private sealed class Harness
    {
        public DateTimeOffset Now { get; set; } = new(2026, 12, 9, 12, 0, 0, TimeSpan.Zero);
        public DeniedAttemptRateLimiter Limiter { get; }

        public Harness(int perWorkspace, int global)
        {
            Limiter = new DeniedAttemptRateLimiter(() => Now, perWorkspace, global);
        }

        public void Advance(TimeSpan delta) => Now = Now.Add(delta);
    }

    [Fact]
    public void WorkspaceAtItsCap_DoesNotBlockAnotherWorkspace()
    {
        var harness = new Harness(perWorkspace: 2, global: 100);
        var workspaceA = Guid.NewGuid();
        var workspaceB = Guid.NewGuid();
        for (var i = 0; i < 5; i++)
        {
            harness.Limiter.TryAcquire(workspaceA, Guid.NewGuid(), Action);
        }

        var admission = harness.Limiter.TryAcquire(workspaceB, Guid.NewGuid(), Action);

        admission.Write.Should().BeTrue("another workspace's budget is its own");
        harness.Limiter.TrackedKeysIn(workspaceA).Should().Be(2);
        harness.Limiter.TrackedKeysIn(workspaceB).Should().Be(1);
    }

    [Fact]
    public void GlobalCap_SweepsExpiredKeys_AndTheWorkspaceOfTheNewKeyKeepsItsEntry()
    {
        // The globally oldest key is the only key of the workspace being written to: the sweep empties that workspace.
        // Its table must not be lost, and the counters must match the tables.
        var harness = new Harness(perWorkspace: 10, global: 2);
        var workspaceA = Guid.NewGuid();
        var workspaceB = Guid.NewGuid();
        harness.Limiter.TryAcquire(workspaceA, Guid.NewGuid(), Action).Write.Should().BeTrue();
        harness.Limiter.TryAcquire(workspaceB, Guid.NewGuid(), Action).Write.Should().BeTrue();
        harness.Advance(TimeSpan.FromMinutes(6));

        var actor = Guid.NewGuid();
        var admission = harness.Limiter.TryAcquire(workspaceA, actor, Action);

        admission.Write.Should().BeTrue();
        harness.Limiter.TrackedKeys.Should().Be(harness.Limiter.RecountedKeys, "the counter equals the real entry count");
        harness.Limiter.TrackedKeysIn(workspaceA).Should().Be(1);
        harness.Limiter.TryAcquire(workspaceA, actor, Action).Write.Should().BeFalse("the new entry was stored, so its repeat is suppressed");
    }

    [Fact]
    public void MoreDistinctKeysThanTheCap_InOneWindow_WriteAtMostTheCap_AndTheRestAreCountedAsOverflow()
    {
        var harness = new Harness(perWorkspace: 3, global: 100);
        var workspace = Guid.NewGuid();
        var actors = Enumerable.Range(0, 10).Select(_ => Guid.NewGuid()).ToArray();

        var written = actors.Count(actor => harness.Limiter.TryAcquire(workspace, actor, Action).Write);

        written.Should().Be(3);
        harness.Limiter.TrackedKeysIn(workspace).Should().Be(3);
        harness.Limiter.OverflowPending(workspace).Should().Be(7);
    }

    [Fact]
    public void TheOverflowCount_AppearsInTheNextRowOfThatWorkspace()
    {
        var harness = new Harness(perWorkspace: 2, global: 100);
        var workspace = Guid.NewGuid();
        var first = Guid.NewGuid();
        harness.Limiter.TryAcquire(workspace, first, Action);
        harness.Limiter.TryAcquire(workspace, Guid.NewGuid(), Action);
        for (var i = 0; i < 4; i++)
        {
            harness.Limiter.TryAcquire(workspace, Guid.NewGuid(), Action).Write.Should().BeFalse();
        }

        harness.Advance(TimeSpan.FromMinutes(6));
        var next = harness.Limiter.TryAcquire(workspace, first, Action);

        next.Write.Should().BeTrue();
        next.OverflowSince.Should().Be(4, "the four refused new keys are carried into the next row");
        harness.Limiter.OverflowPending(workspace).Should().Be(0);
    }

    [Fact]
    public void AnActorRotatingKeys_CannotBuyARowPerRequest_InOneWindow()
    {
        var harness = new Harness(perWorkspace: 200, global: 10_000);
        var workspace = Guid.NewGuid();

        var written = Enumerable.Range(0, 1000).Count(_ => harness.Limiter.TryAcquire(workspace, Guid.NewGuid(), Action).Write);

        written.Should().Be(200);
    }

    [Fact]
    public void AfterTheWindowExpires_EntriesAreSwept_AndNewKeysAreAdmitted()
    {
        var harness = new Harness(perWorkspace: 2, global: 100);
        var workspace = Guid.NewGuid();
        harness.Limiter.TryAcquire(workspace, Guid.NewGuid(), Action);
        harness.Limiter.TryAcquire(workspace, Guid.NewGuid(), Action);
        harness.Limiter.TryAcquire(workspace, Guid.NewGuid(), Action).Write.Should().BeFalse();

        harness.Advance(TimeSpan.FromMinutes(6));
        var admitted = harness.Limiter.TryAcquire(workspace, Guid.NewGuid(), Action);

        admitted.Write.Should().BeTrue();
        harness.Limiter.TrackedKeysIn(workspace).Should().Be(1, "the two expired entries were swept");
        harness.Limiter.TrackedKeys.Should().Be(harness.Limiter.RecountedKeys);
    }

    [Fact]
    public void SuppressedRepeats_AppearInTheNextRowForTheKey()
    {
        var harness = new Harness(perWorkspace: 10, global: 100);
        var workspace = Guid.NewGuid();
        var actor = Guid.NewGuid();

        harness.Limiter.TryAcquire(workspace, actor, Action).SuppressedSince.Should().Be(0);
        for (var i = 0; i < 3; i++)
        {
            harness.Advance(TimeSpan.FromSeconds(30));
            harness.Limiter.TryAcquire(workspace, actor, Action).Write.Should().BeFalse();
        }

        harness.Advance(TimeSpan.FromMinutes(5));
        var written = harness.Limiter.TryAcquire(workspace, actor, Action);

        written.Write.Should().BeTrue();
        written.SuppressedSince.Should().Be(3);
    }

    [Fact]
    public void Memory_StaysUnderTheGlobalCap_UnderAFloodAcrossWorkspaces()
    {
        var harness = new Harness(perWorkspace: 5, global: 20);
        var workspaces = Enumerable.Range(0, 3).Select(_ => Guid.NewGuid()).ToArray();

        for (var i = 0; i < 1000; i++)
        {
            harness.Limiter.TryAcquire(workspaces[i % workspaces.Length], Guid.NewGuid(), Action);
        }

        harness.Limiter.TrackedKeys.Should().BeLessThanOrEqualTo(20);
        harness.Limiter.TrackedKeys.Should().Be(harness.Limiter.RecountedKeys);
        foreach (var workspace in workspaces)
        {
            harness.Limiter.TrackedKeysIn(workspace).Should().BeLessThanOrEqualTo(5);
        }
    }
}
