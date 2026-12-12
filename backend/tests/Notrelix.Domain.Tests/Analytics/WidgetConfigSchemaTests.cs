using System.Text.Json;
using FluentAssertions;
using Notrelix.Domain.Analytics.Dashboards;
using Notrelix.Domain.Analytics.Metrics;
using Notrelix.Domain.Analytics.Snapshots;
using Notrelix.Domain.Analytics.Widgets;

namespace Notrelix.Domain.Tests.Analytics;

public class WidgetConfigSchemaTests
{
    private const string V1 = """{"scope":{},"weeks":8}""";
    private const string V2 = """{"schemaVersion":2,"metricVersion":1,"scope":{},"weeks":8}""";

    private static JsonValue Json(string json) => JsonValue.Create(json);

    private static MetricRegistry WithSecondVersion()
    {
        var registry = new MetricRegistry();
        var v1 = MetricCatalog.Registry.Find("overdue-items", 1)!;
        registry.Register(v1);
        registry.Register(v1 with { Version = 2, Meaning = "Open Items past due, archived groups excluded" });
        return registry;
    }

    [Fact]
    public void Mixed_schema_1_and_2_rows_both_load_as_the_current_schema()
    {
        var old = WidgetConfigSchema.Read(Json(V1));
        var current = WidgetConfigSchema.Read(Json(V2));

        old.GetProperty("schemaVersion").GetInt32().Should().Be(WidgetConfigSchema.Current);
        old.GetProperty("metricVersion").GetInt32().Should().Be(1, "a schema 1 row implied the first Metric version");
        current.GetProperty("metricVersion").GetInt32().Should().Be(1);
        old.GetProperty("weeks").GetInt32().Should().Be(8);
        WidgetConfigSchema.Read(Json(old.GetRawText())).GetRawText().Should().Be(old.GetRawText(), "reading is idempotent");
    }

    [Fact]
    public void A_schema_this_build_does_not_know_fails_clearly()
    {
        var read = () => WidgetConfigSchema.Read(Json("""{"schemaVersion":9,"scope":{},"weeks":8}"""));
        read.Should().Throw<InvalidOperationException>().WithMessage("*schema 9*");
    }

    [Theory]
    [InlineData(V1)]
    [InlineData(V2)]
    public void Both_stored_schemas_are_valid_configs(string config)
    {
        WidgetConfigValidator.Validate(WidgetType.OverdueItems, Json(config)).IsValid.Should().BeTrue();
    }

    [Theory]
    [InlineData("""{"metricVersion":1,"scope":{},"weeks":8}""", "needs 'schemaVersion' 2")]
    [InlineData("""{"schemaVersion":3,"scope":{},"weeks":8}""", "schemaVersion")]
    [InlineData("""{"schemaVersion":2,"metricVersion":2,"scope":{},"weeks":8}""", "not a released version")]
    [InlineData("""{"schemaVersion":2,"metricVersion":"1","scope":{},"weeks":8}""", "whole number")]
    public void A_config_naming_an_unknown_schema_or_unreleased_Metric_version_is_refused(string config, string reason)
    {
        var (valid, error) = WidgetConfigValidator.Validate(WidgetType.OverdueItems, Json(config));
        valid.Should().BeFalse();
        error.Should().Contain(reason);
    }

    [Fact]
    public void A_widget_stays_on_its_version_while_a_newer_one_is_released()
    {
        var registry = WithSecondVersion();
        using var v1 = JsonDocument.Parse(V2);
        WidgetConfigSchema.Validate(WidgetType.OverdueItems, v1.RootElement, registry).Should().BeNull();
        WidgetConfigSchema.MetricVersionOf(v1.RootElement).Should().Be(1, "a widget keeps its Metric version until it is moved");

        using var v2 = JsonDocument.Parse("""{"schemaVersion":2,"metricVersion":2,"scope":{},"weeks":8}""");
        WidgetConfigSchema.Validate(WidgetType.OverdueItems, v2.RootElement, registry).Should().BeNull();
        registry.Latest().Single().Version.Should().Be(2);
    }

    [Fact]
    public void Snapshot_payloads_read_by_their_schema_and_an_unknown_one_fails_clearly()
    {
        var v1 = ReportSnapshotPayload.CreateV1("BoardSummary", JsonValue.Create("""{"total":1}"""));
        ReportSnapshotPayloadReader.Read(v1).Should().Be(v1);

        var future = ReportSnapshotPayload.Create("BoardSummary", 7, JsonValue.Create("""{"total":1}"""));
        var read = () => ReportSnapshotPayloadReader.Read(future);
        read.Should().Throw<InvalidOperationException>().WithMessage("*schema 7*");
    }
}
