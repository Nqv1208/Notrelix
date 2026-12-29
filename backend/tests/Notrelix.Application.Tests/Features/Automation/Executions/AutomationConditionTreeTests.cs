using Notrelix.Application.Features.Automation.Ports.WorkManagement;
using Notrelix.Application.Features.Automation.Rules.Services;
using Notrelix.Application.Features.Workspaces.Public.Teams;
using DomainBusinessRuleException = Notrelix.Domain.Common.Exceptions.BusinessRuleException;

namespace Notrelix.Application.Tests.Features.Automation.Executions;

/// <summary>UC-AUT-C03: any/all with one nested group, and tests on who caused the trigger and on elapsed time.</summary>
public sealed class AutomationConditionTreeTests
{
    private static readonly Guid Workspace = Guid.CreateVersion7();
    private static readonly Guid Board = Guid.CreateVersion7();
    private static readonly Guid Group = Guid.CreateVersion7();
    private static readonly Guid Option = Guid.CreateVersion7();
    private static readonly Guid Actor = Guid.CreateVersion7();
    private static readonly Guid Team = Guid.CreateVersion7();
    private static readonly DateTimeOffset Now = new(2026, 12, 20, 8, 0, 0, TimeSpan.Zero);

    private static readonly WorkActionItemFacts Facts =
        new(Group, Option, "t", new Dictionary<Guid, string>(), Now.AddDays(-5), Now.AddDays(-2));

    private static async Task<bool> Holds(string json, Guid? actor = null, ITeamMembershipFacts? teams = null)
    {
        AutomationConditions.TryParse(json, out var root).Should().BeTrue();
        return await AutomationConditions.HoldsAsync(root, Facts, actor, Now, Workspace, teams, CancellationToken.None);
    }

    private static string InGroup(Guid group) => $$"""{"type":"group","groupId":"{{group}}"}""";

    [Fact]
    public async Task AnyHoldsWhenOneTestHolds_AndANestedGroupIsOneEntry()
    {
        var wrong = InGroup(Guid.NewGuid());
        var right = InGroup(Group);

        (await Holds($$"""{"any":[{{wrong}},{{right}}]}""")).Should().BeTrue();
        (await Holds($$"""{"any":[{{wrong}}]}""")).Should().BeFalse();
        (await Holds($$"""{"all":[{{right}},{"any":[{{wrong}},{{right}}]}]}""")).Should().BeTrue();
        (await Holds($$"""{"all":[{{right}},{"all":[{{wrong}},{{right}}]}]}""")).Should().BeFalse();
        (await Holds($$"""{"any":[{{wrong}},{"all":[{{right}},{{right}}]}]}""")).Should().BeTrue();
    }

    [Theory]
    [InlineData("""{"all":[{"all":[{"all":[]}]}]}""")] // two levels of nesting
    [InlineData("""{"all":[{"any":[]}]}""")]
    [InlineData("""{"all":[],"any":[]}""")]
    [InlineData("""{"all":[{"type":"elapsed","since":"updated","days":1}]}""")]
    [InlineData("""{"all":[{"type":"elapsed","since":"due","days":-1}]}""")]
    [InlineData("""{"all":[{"type":"actor"}]}""")]
    public void AMalformedTree_IsRefused(string json) =>
        AutomationConditions.TryParse(json, out _).Should().BeFalse();

    [Fact]
    public void TheLimitCountsTestsInsideGroups()
    {
        string Json(int inner) => $$"""{"all":[{{InGroup(Group)}},{"any":[{{string.Join(",", Enumerable.Repeat(InGroup(Group), inner))}}]}]}""";

        AutomationConditions.TryParse(Json(AutomationConditions.MaxConditions - 1), out _).Should().BeTrue();
        AutomationConditions.TryParse(Json(AutomationConditions.MaxConditions), out _).Should().BeFalse();
    }

    [Fact]
    public async Task ActorAndTeam_ReadWhoCausedTheTrigger_AndNeverHoldForNobody()
    {
        var teams = new Mock<ITeamMembershipFacts>();
        teams.Setup(t => t.CurrentTeamIdsAsync(Workspace, It.IsAny<Guid>(), It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);
        teams.Setup(t => t.CurrentTeamIdsAsync(Workspace, Actor, It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([Team]);
        var actor = $$"""{"all":[{"type":"actor","userId":"{{Actor}}"}]}""";
        var team = $$"""{"all":[{"type":"team","teamId":"{{Team}}"}]}""";

        (await Holds(actor, Actor)).Should().BeTrue();
        (await Holds(actor, Guid.NewGuid())).Should().BeFalse();
        (await Holds(actor)).Should().BeFalse();
        (await Holds(team, Actor, teams.Object)).Should().BeTrue();
        (await Holds(team, Guid.NewGuid(), teams.Object)).Should().BeFalse();
        (await Holds(team, null, teams.Object)).Should().BeFalse();
        (await Holds(team, Actor)).Should().BeFalse("without the membership read the test fails closed");
    }

    [Theory]
    [InlineData("created", 5, true)]
    [InlineData("created", 6, false)]
    [InlineData("due", 0, true)]
    [InlineData("due", 3, false)]
    public async Task Elapsed_CountsFromCreationOrDueDate(string since, int days, bool expected) =>
        (await Holds($$"""{"all":[{"type":"elapsed","since":"{{since}}","days":{{days}}}]}""")).Should().Be(expected);

    [Fact]
    public void AScheduledRule_CannotNameAPersonOrATeam()
    {
        var assemble = () => AutomationRuleAssembler.Assemble(
            "ScheduleTrigger", """{"repeat":"daily","time":"09:00","timeZone":"UTC","missed":"skip"}""", Board,
            [new RuleActionInput("ChangeStatus", $$"""{"optionId":"{{Option}}"}""")],
            $$"""{"any":[{"type":"actor","userId":"{{Actor}}"}]}""");

        assemble.Should().Throw<DomainBusinessRuleException>().WithMessage("*person*");
    }

    [Fact]
    public async Task AGoneTeamInsideAGroup_IsRefusedAtSave_AndReportedAtItsGroup()
    {
        var teams = new Mock<ITeamMembershipFacts>();
        teams.Setup(t => t.ActiveTeamIdsAsync(Workspace, It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);
        var authority = new AutomationExecutorAuthority(Mock.Of<IWorkActionPort>(), teams: teams.Object);
        var configuration = AutomationRuleAssembler.Assemble(
            "ItemCreated", "{}", Board,
            [new RuleActionInput("ChangeStatus", $$"""{"optionId":"{{Option}}"}""")],
            $$"""{"all":[{{InGroup(Group)}},{"any":[{"type":"team","teamId":"{{Team}}"}]}]}""");
        var account = Guid.CreateVersion7();

        var save = () => authority.EnsureRuleAsync(account, Workspace, Actor, configuration, Board, CancellationToken.None);

        await save.Should().ThrowAsync<NotFoundException>();
        var broken = await authority.FindBrokenReferencesAsync(account, Workspace, Actor, configuration, Board, null, CancellationToken.None);
        broken.Should().ContainSingle().Which.Field.Should().Be("conditions[1]");
    }
}
