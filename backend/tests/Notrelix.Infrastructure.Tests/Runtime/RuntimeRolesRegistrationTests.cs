using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Notrelix.Infrastructure.Options;

namespace Notrelix.Infrastructure.Tests.Runtime;

/// <summary>
/// The worker's hosted services are registered only when the worker role is selected. Every other role
/// starts no background loop; the readiness-only role guard is the one hosted service every role keeps.
/// </summary>
public class RuntimeRolesRegistrationTests
{
    private static IConfiguration EmptyConfig() => new ConfigurationBuilder().Build();

    private static int WorkerHostedServiceCount(RuntimeRoles roles)
    {
        var services = new ServiceCollection();
        services.AddBackgroundJobs(EmptyConfig(), roles);

        return services.Count(d => d.ServiceType == typeof(IHostedService));
    }

    [Fact]
    public void WithoutWorkerRole_NoWorkerHostedServiceIsRegistered()
    {
        WorkerHostedServiceCount(RuntimeRoles.FromTokens(["api"])).Should().Be(0);
        WorkerHostedServiceCount(RuntimeRoles.FromTokens(["realtime"])).Should().Be(0);
        WorkerHostedServiceCount(RuntimeRoles.FromTokens(["api", "realtime"])).Should().Be(0);
    }

    [Fact]
    public void WithWorkerRole_EveryBackgroundJobIsRegistered()
    {
        // The 15th hosted service is the page quiet-version sweep; the 18th is the deleted-channel purge; the 19th and 20th are the Inbox retention and the deleted-page purge; the 21st and 22nd are the notification email and the notification digest. The 23rd is the automation run history retention sweep; the 24th is the account invitation expiry sweep. The 25th is the scheduled rule sweep. The 26th is the webhook retry sweep that sends again the deliveries whose Retry-After wait ended. The 28th is the billing event processor; the 29th is the billing lifecycle worker. The 30th makes the provider calls of checkout and portal operations. The 31st dead-letters ordered-delivery events whose gap never closed. The 32nd runs the dashboard export jobs. The 33rd prunes old reporting snapshots. The 34th is the payment method notice worker. The 35th compares the work item placements with the boards once a day. The 36th settles the automation runs whose provider call was interrupted. The 37th sends board item edits to the GitHub issues they mirror.
        WorkerHostedServiceCount(RuntimeRoles.FromTokens(["worker"])).Should().Be(37);
        WorkerHostedServiceCount(RuntimeRoles.All).Should().Be(37);
    }

    [Fact]
    public void DefaultRoles_AreAllRoles()
    {
        var services = new ServiceCollection();
        services.AddBackgroundJobs(EmptyConfig());

        services.Count(d => d.ServiceType == typeof(IHostedService)).Should().Be(37);
    }
}
