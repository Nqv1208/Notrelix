using FluentAssertions;
using Notrelix.Domain.Analytics.Dashboards;
using Notrelix.Domain.Analytics.Widgets;

namespace Notrelix.Domain.Tests.Analytics.Dashboards;

public class WidgetConfigValidatorTests
{
    private static (bool IsValid, string? Error) Check(string json, WidgetType type = WidgetType.ItemsByStatus) =>
        WidgetConfigValidator.Validate(type, JsonValue.Create(json));

    [Theory]
    [InlineData("""{"weeks":4,"scope":{}}""")]
    [InlineData("""{"weeks":26,"scope":{"boardIds":["11111111-1111-1111-1111-111111111111"],"spaceIds":[]}}""")]
    public void AValidConfigPasses(string json) => Check(json).IsValid.Should().BeTrue();

    [Theory]
    [InlineData("""{"weeks":5,"scope":{}}""")]
    [InlineData("""{"scope":{}}""")]
    [InlineData("""{"weeks":8}""")]
    [InlineData("""{"weeks":8,"scope":{},"extra":1}""")]
    [InlineData("""{"weeks":8,"scope":{"personIds":[]}}""")]
    [InlineData("""{"weeks":8,"scope":{"boardIds":"x"}}""")]
    [InlineData("""{"weeks":8,"scope":{"boardIds":["not-a-guid"]}}""")]
    [InlineData("""{"weeks":8,"scope":{"boardIds":["11111111-1111-1111-1111-111111111111","11111111-1111-1111-1111-111111111111"]}}""")]
    [InlineData("""[]""")]
    public void ABadConfigIsRefused(string json) => Check(json).IsValid.Should().BeFalse();

    [Fact]
    public void MoreThanTwentyIdsAreRefused()
    {
        var ids = string.Join(",", Enumerable.Range(0, 21).Select(_ => $"\"{Guid.NewGuid()}\""));
        Check("{\"weeks\":8,\"scope\":{\"boardIds\":[" + ids + "]}}").IsValid.Should().BeFalse();
    }

    [Fact]
    public void EveryKindUsesTheSameContract() =>
        Enum.GetValues<WidgetType>().Should().OnlyContain(t => Check("""{"weeks":12,"scope":{}}""", t).IsValid);
}
