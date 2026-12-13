using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Notrelix.Infrastructure.Observability;

namespace Notrelix.Infrastructure.Tests.Observability;

public class StartupProgressTests
{
    private sealed class Lifetime : IHostApplicationLifetime
    {
        private readonly CancellationTokenSource _started = new();
        public CancellationToken ApplicationStarted => _started.Token;
        public CancellationToken ApplicationStopping => CancellationToken.None;
        public CancellationToken ApplicationStopped => CancellationToken.None;
        public void StartNow() => _started.Cancel();
        public void StopApplication() { }
    }

    [Fact]
    public void Startup_IsNotDone_UntilTheApplicationHasStarted_AndTheRoleGuardHasFinished()
    {
        var lifetime = new Lifetime();
        var progress = new StartupProgress(lifetime);
        progress.IsStarted.Should().BeFalse("nothing has finished");

        progress.RoleGuardFinished(RoleGuardOutcome.Verified);
        progress.IsStarted.Should().BeFalse("the guard passed but the application has not started");

        lifetime.StartNow();
        progress.IsStarted.Should().BeTrue();
    }

    [Fact]
    public void Startup_StaysNotDone_WhenTheApplicationStartedButTheRoleGuardHasNotReported()
    {
        var lifetime = new Lifetime();
        var progress = new StartupProgress(lifetime);

        lifetime.StartNow();

        progress.RoleGuard.Should().Be(RoleGuardOutcome.Pending);
        progress.IsStarted.Should().BeFalse("a start before the role guard has passed must not read as started");
    }

    [Fact]
    public async Task RoleGuard_WhenSwitchedOff_ReportsSkippedSoStartupCanComplete()
    {
        var lifetime = new Lifetime();
        var progress = new StartupProgress(lifetime);
        var guard = new RuntimeDatabaseRoleGuard(
            new ServiceCollection().BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(),
            Microsoft.Extensions.Options.Options.Create(new RlsOptions { RoleEnforcement = RlsRoleEnforcementMode.Off }),
            NullLogger<RuntimeDatabaseRoleGuard>.Instance,
            progress);

        await guard.StartAsync(CancellationToken.None);

        progress.RoleGuard.Should().Be(RoleGuardOutcome.Skipped);
    }

    [Fact]
    public void A_hostless_service_collection_builds_it_and_it_never_reports_started()
    {
        using var provider = new ServiceCollection().AddSingleton<StartupProgress>().BuildServiceProvider();

        var progress = provider.GetRequiredService<StartupProgress>();
        progress.RoleGuardFinished(RoleGuardOutcome.Verified);

        progress.IsStarted.Should().BeFalse();
    }
}
