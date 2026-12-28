using FluentAssertions;
using Notrelix.Domain.Analytics.Metrics;
using Notrelix.Domain.Analytics.Sources;

namespace Notrelix.Domain.Tests.Analytics.Sources;

public class AnalyticalSourceRegistryTests
{
    private static AnalyticalSource Source(
        string id = "work-management.items", string owner = "WorkManagement", string identity = "Item id", string scope = "One workspace",
        string correction = "Live", string deletion = "Leaves the figure", IReadOnlyList<string>? contracts = null) =>
        new(id, owner, AnalyticalSourceKind.Query, contracts ?? ["IItemFacts"], identity, scope, correction, deletion, AnalyticalSourceSecurity.Counts);

    public static TheoryData<AnalyticalSource, string> Incomplete => new()
    {
        { Source(owner: " "), "Owner" },
        { Source(identity: ""), "Identity" },
        { Source(scope: ""), "Scope" },
        { Source(correction: ""), "Correction" },
        { Source(deletion: " "), "Deletion" },
        { Source(contracts: []), "contract" },
        { Source(contracts: [" "]), "contract" },
        { Source(id: "Items"), "context.facts" },
        { Source() with { Kind = (AnalyticalSourceKind)9 }, "Kind" },
        { Source() with { Security = (AnalyticalSourceSecurity)9 }, "Security" },
    };

    [Theory]
    [MemberData(nameof(Incomplete))]
    public void A_source_that_leaves_a_question_open_is_not_admitted(AnalyticalSource source, string missing)
    {
        var registry = new AnalyticalSourceRegistry();

        var admit = () => registry.Admit(source);

        admit.Should().Throw<ArgumentException>().WithMessage($"*{missing}*");
        registry.Admitted().Should().BeEmpty();
    }

    [Fact]
    public void An_id_is_admitted_once()
    {
        var registry = new AnalyticalSourceRegistry();
        registry.Admit(Source());

        var again = () => registry.Admit(Source(deletion: "Something else"));

        again.Should().Throw<InvalidOperationException>();
        registry.Find("work-management.items")!.Deletion.Should().Be("Leaves the figure");
    }

    [Fact]
    public void A_metric_may_name_an_admitted_source_and_no_other()
    {
        var sources = new AnalyticalSourceRegistry();
        sources.Admit(Source());
        var metrics = new MetricRegistry(sources);
        MetricDefinition Metric(string source) => new(
            "items", 1, "analytics", "Items", "Items in the workspace", "count", source, "workspace", "count", [], "none", "UTC",
            MetricFreshness.Live, "0 only when readable", "readable boards only");

        metrics.Register(Metric("work-management.items")).Should().Be(MetricRegistration.Added);

        var unknown = () => metrics.Register(Metric("billing.invoices") with { Id = "invoices" });
        unknown.Should().Throw<ArgumentException>().WithMessage("*billing.invoices*not an admitted source*");
    }

    [Fact]
    public void Every_released_metric_names_a_source_of_the_catalog() =>
        MetricCatalog.Registry.Released().Should().NotBeEmpty()
            .And.OnlyContain(m => AnalyticalSourceCatalog.Registry.Find(m.Source) != null);
}
