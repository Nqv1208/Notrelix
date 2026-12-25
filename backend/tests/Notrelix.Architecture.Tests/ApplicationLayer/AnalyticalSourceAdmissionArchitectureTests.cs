using System.Reflection;
using MassTransit;
using Notrelix.Domain.Analytics.Sources;

namespace Notrelix.Architecture.Tests.ApplicationLayer;

/// <summary>
/// ANA-005: Analytics counts only facts of an admitted source. The catalog and the code are kept equal in both directions, so a
/// new facts contract or event cannot reach a figure before its owner, identity, scope, correction and deletion are written down.
/// </summary>
public class AnalyticalSourceAdmissionArchitectureTests
{
    /// <summary>Contracts of other contexts that carry no fact to count: who may read what, and who is a member.</summary>
    private static readonly string[] NotFacts =
    [
        "Notrelix.Application.Features.Governance.Public.Visibility",
        "Notrelix.Application.Features.Workspaces.Public.Members",
        "Notrelix.Application.Features.Workspaces.Public.SpaceSubtree",
        "Notrelix.Application.Features.WorkManagement.Public.BoardTitles",
    ];

    private static readonly Assembly Application = typeof(Notrelix.Application.Features.Analytics.Placements.Services.WorkspaceWorkItemPlacementService).Assembly;
    private static readonly Assembly Infrastructure = typeof(Notrelix.Infrastructure.Data.ApplicationDbContext).Assembly;

    private static IEnumerable<Type> LoadableTypes(Assembly assembly) => assembly.GetTypes().Where(t => t is { IsClass: true, IsAbstract: false });

    /// <summary>The public contracts of other contexts that an Analytics handler, service or adapter is given.</summary>
    private static HashSet<Type> QueriesUsed() =>
        LoadableTypes(Application).Where(t => t.Namespace?.StartsWith("Notrelix.Application.Features.Analytics", StringComparison.Ordinal) == true)
            .Concat(LoadableTypes(Infrastructure).Where(t =>
                t.Namespace?.StartsWith("Notrelix.Infrastructure.CrossContext.Analytics", StringComparison.Ordinal) == true
                && t.GetInterfaces().Any(i => i.Namespace?.StartsWith("Notrelix.Application.Features.Analytics", StringComparison.Ordinal) == true)))
            .SelectMany(t => t.GetConstructors().SelectMany(c => c.GetParameters()).Select(p => p.ParameterType))
            .Where(p => p.IsInterface && p.Namespace?.StartsWith("Notrelix.Application.Features.", StringComparison.Ordinal) == true
                && p.Namespace.Contains(".Public.", StringComparison.Ordinal)
                && !NotFacts.Contains(p.Namespace))
            .ToHashSet();

    private static HashSet<Type> EventsUsed() =>
        LoadableTypes(Infrastructure).Where(t => t.Namespace == "Notrelix.Infrastructure.Messaging.Consumers.Analytics")
            .SelectMany(t => t.GetInterfaces())
            .Where(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IConsumer<>))
            .Select(i => i.GetGenericArguments()[0])
            .ToHashSet();

    [Fact]
    public void EveryFactAnalyticsUses_ComesFromAnAdmittedSource_AndEveryAdmittedContractIsUsed()
    {
        var used = QueriesUsed().Concat(EventsUsed()).ToHashSet();
        used.Should().NotBeEmpty();

        var admitted = AnalyticalSourceCatalog.Registry.Admitted().SelectMany(s => s.Contracts).ToHashSet();

        used.Select(t => t.Name).ToHashSet().Should().BeEquivalentTo(
            admitted, "a contract Analytics counts from is admitted in AnalyticalSourceCatalog, and an entry nothing uses is removed");
    }

    [Fact]
    public void EachAdmittedContract_BelongsToTheContextNamedAsItsOwner()
    {
        var used = QueriesUsed().Concat(EventsUsed()).ToLookup(t => t.Name);

        foreach (var source in AnalyticalSourceCatalog.Registry.Admitted())
            foreach (var contract in source.Contracts)
                used[contract].Should().ContainSingle()
                    .Which.Namespace.Should().Contain($".{source.Owner}", $"'{source.Id}' says {source.Owner} owns {contract}");
    }
}
