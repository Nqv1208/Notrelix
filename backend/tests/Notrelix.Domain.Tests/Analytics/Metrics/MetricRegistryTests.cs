using FluentAssertions;
using Notrelix.Domain.Analytics.Metrics;
using Notrelix.Domain.Analytics.Sources;
using Notrelix.Domain.Analytics.Widgets;

namespace Notrelix.Domain.Tests.Analytics.Metrics;

public class MetricRegistryTests
{
    private static MetricDefinition Def(
        string id = "work-item-count", int version = 1, string owner = "analytics", string meaning = "Items in the workspace",
        string zeroRule = "0 only when the source is healthy", string unit = "count") =>
        new(id, version, owner, "Work item count", meaning, unit, AnalyticalSourceCatalog.WorkReport, "workspace", "count",
            ["board"], "none", "UTC", MetricFreshness.Live, zeroRule, "readable boards only");

    [Fact]
    public void A_definition_without_a_zero_rule_is_rejected()
    {
        var registry = new MetricRegistry(AnalyticalSourceCatalog.Registry);
        var register = () => registry.Register(Def(zeroRule: " "));
        register.Should().Throw<ArgumentException>().WithMessage("*ZeroRule*");
        registry.Released().Should().BeEmpty();
    }

    [Fact]
    public void Registering_the_same_definition_twice_is_a_no_op()
    {
        var registry = new MetricRegistry(AnalyticalSourceCatalog.Registry);
        registry.Register(Def()).Should().Be(MetricRegistration.Added);
        registry.Register(Def()).Should().Be(MetricRegistration.NoOp);
        registry.Released().Should().ContainSingle();
    }

    [Fact]
    public void A_changed_meaning_at_the_same_version_is_refused()
    {
        var registry = new MetricRegistry(AnalyticalSourceCatalog.Registry);
        registry.Register(Def());
        var change = () => registry.Register(Def(meaning: "Something else"));
        change.Should().Throw<InvalidOperationException>().WithMessage("*new version*");
        registry.Find("work-item-count", 1)!.Meaning.Should().Be("Items in the workspace");
    }

    [Fact]
    public void Two_owners_for_one_id_are_refused()
    {
        var registry = new MetricRegistry(AnalyticalSourceCatalog.Registry);
        registry.Register(Def());
        var other = () => registry.Register(Def(version: 2, owner: "billing"));
        other.Should().Throw<InvalidOperationException>().WithMessage("*owned by*");
    }

    [Theory]
    [InlineData("Work Item")]
    [InlineData("")]
    [InlineData("-x")]
    public void An_id_that_is_not_kebab_case_is_refused(string id)
    {
        var register = () => new MetricRegistry(AnalyticalSourceCatalog.Registry).Register(Def(id: id));
        register.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void An_unknown_unit_is_refused()
    {
        var register = () => new MetricRegistry(AnalyticalSourceCatalog.Registry).Register(Def(unit: "pizzas"));
        register.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void A_new_version_sits_beside_the_old_one_and_Latest_names_the_newest()
    {
        var registry = new MetricRegistry(AnalyticalSourceCatalog.Registry);
        registry.Register(Def());
        registry.Register(Def(version: 2, meaning: "Items, archived excluded")).Should().Be(MetricRegistration.Added);

        registry.Released().Select(d => d.Key).Should().Equal("work-item-count:v1", "work-item-count:v2");
        registry.Latest().Should().ContainSingle().Which.Version.Should().Be(2);
        registry.Find("work-item-count", 1)!.Meaning.Should().Be("Items in the workspace");
    }

    [Fact]
    public void Every_widget_kind_has_a_released_Metric()
    {
        foreach (var type in Enum.GetValues<WidgetType>())
            MetricCatalog.Registry.Find(MetricCatalog.IdOf(type), 1).Should().NotBeNull($"{type} needs a Metric");
    }
}
