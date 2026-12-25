using System.Reflection;
using Notrelix.Application.Features.Automation.Operator;
using Notrelix.Domain.Automation.Rules;

namespace Notrelix.Application.Tests.Features.Automation.Operator;

public class AutomationBacklogTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 25, 9, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(0, AutomationBacklogState.Current)]
    [InlineData(299, AutomationBacklogState.Current)]
    [InlineData(300, AutomationBacklogState.Lagging)]
    [InlineData(3599, AutomationBacklogState.Lagging)]
    [InlineData(3600, AutomationBacklogState.Stalled)]
    public void TheState_FollowsTheAgeOfTheOldestRun(int seconds, AutomationBacklogState expected) =>
        AutomationBacklogPolicy.StateOf(TimeSpan.FromSeconds(seconds)).Should().Be(expected);

    [Fact]
    public void ARunFromAClockThatIsAhead_IsNotNegativelyOld()
    {
        AutomationBacklogPolicy.AgeOf(Now.AddSeconds(3), Now).Should().Be(TimeSpan.Zero);
        AutomationBacklogPolicy.AgeOf(null, Now).Should().Be(TimeSpan.Zero);
        AutomationBacklogPolicy.AgeOf(Now.AddMinutes(-7), Now).Should().Be(TimeSpan.FromMinutes(7));
    }

    /// <summary>A stop reason added without a code would reach the operator as "other" and say nothing.</summary>
    [Fact]
    public void EveryReasonThePlatformStopsARuleFor_HasACode()
    {
        var reasons = new[] { typeof(AutomationStopCodes).Assembly, typeof(AutomationRule).Assembly }
            .SelectMany(assembly => assembly.GetTypes())
            .Where(type => type.Namespace?.Contains(".Automation") == true)
            .SelectMany(type => type.GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic))
            .Where(field => field is { IsLiteral: true } && field.FieldType == typeof(string) && field.Name.EndsWith("Reason", StringComparison.Ordinal))
            .Select(field => (string)field.GetRawConstantValue()!)
            .Distinct()
            .ToList();

        reasons.Should().HaveCountGreaterThan(5);
        AutomationStopCodes.Patterns.Select(p => p.Pattern).Should().Contain(reasons)
            .And.Contain(["Disabled after % consecutive failed executions.", "The rule cannot be enabled: % target(s) it names are archived or deleted."]);
    }
}
