using Notrelix.Application.Common.Auditing;
using Microsoft.EntityFrameworkCore;
using Notrelix.Application.Features.Automation.Ports.WorkManagement;
using Notrelix.Application.Features.Automation.Rules.Commands.CreateAutomationRule;
using Notrelix.Application.Features.Automation.Rules.Services;
using Notrelix.Domain.Automation.RulesEngine;

namespace Notrelix.Application.Tests.Features.Automation.Executions;

/// <summary>
/// UC-AUT-C01: what a rule may hold as conditions when it is saved. Up to ten, only the three known kinds, only on a
/// board rule, and only about things that belong to that board.
/// </summary>
public sealed class AutomationConditionSaveTests
{
    private static readonly Guid AccountId = Guid.CreateVersion7();
    private static readonly Guid WorkspaceId = Guid.CreateVersion7();
    private static readonly Guid Executor = Guid.CreateVersion7();
    private static readonly Guid BoardId = Guid.CreateVersion7();
    private static readonly Guid Option = Guid.CreateVersion7();

    private static string Conditions(int count) =>
        $$"""{"all":[{{string.Join(",", Enumerable.Range(0, count).Select(_ => $$"""{"type":"status","optionId":"{{Option}}"}"""))}}]}""";

    private static AutomationConfiguration Assemble(Guid? board, string conditions) =>
        AutomationRuleAssembler.Assemble(
            "ItemCreated", "{}", board,
            [new RuleActionInput("ChangeStatus", $$"""{"optionId":"{{Option}}"}""")], conditions);

    [Fact]
    public void TenConditionsAreSaved_ElevenAreRefused()
    {
        Assemble(BoardId, Conditions(10)).Condition.Should().NotBeNull();

        var tooMany = () => Assemble(BoardId, Conditions(11));

        tooMany.Should().Throw<Notrelix.Domain.Common.Exceptions.BusinessRuleException>();
    }

    [Fact]
    public void AnUnknownConditionKind_IsRefusedAtSave()
    {
        var unknown = () => Assemble(BoardId, """{"all":[{"type":"or","left":1}]}""");

        unknown.Should().Throw<Notrelix.Domain.Common.Exceptions.BusinessRuleException>();
    }

    [Fact]
    public void ConditionsOnAWorkspaceRule_AreRefusedBecauseItHasNoItemToRead()
    {
        var workspaceWide = () => Assemble(null, Conditions(1));

        workspaceWide.Should().Throw<Notrelix.Domain.Common.Exceptions.BusinessRuleException>();
    }

    [Fact]
    public async Task AConditionAboutAnotherBoardsStatus_IsRefusedByTheBoardAtSave()
    {
        var port = new Mock<IWorkActionPort>();
        port.Setup(p => p.EnsureStatusOptionAsync(BoardId, Option, It.IsAny<AutomationPrincipal>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new NotFoundException("StatusOption", Option));
        var authority = new AutomationExecutorAuthority(port.Object);

        var save = () => authority.EnsureRuleAsync(
            AccountId, WorkspaceId, Executor, Assemble(BoardId, Conditions(1)), BoardId, CancellationToken.None);

        await save.Should().ThrowAsync<NotFoundException>("the condition names a status the rule's board does not have");
    }

    [Fact]
    public async Task ATriggerGroupOfAnotherBoard_IsRefusedAtSave_AndNoRuleIsCreated()
    {
        using var context = new TestAutomationDbContext(
            new DbContextOptionsBuilder<TestAutomationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString("N")).Options);
        var foreignGroup = Guid.CreateVersion7();
        var port = new Mock<IWorkActionPort>();
        port.Setup(p => p.EnsureBoardGroupAsync(BoardId, foreignGroup, It.IsAny<AutomationPrincipal>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new NotFoundException("Group", foreignGroup));
        var request = Mock.Of<ICurrentRequestContext>(r => r.UserId == Executor && r.RequireAccountId() == AccountId);
        var handler = new CreateAutomationRuleCommandHandler(
            context, request, Mock.Of<IDateTimeProvider>(c => c.UtcNow == DateTimeOffset.UtcNow),
            new AutomationExecutorAuthority(port.Object), port.Object, new Mock<IAuditService>().Object);

        var save = () => handler.Handle(
            new CreateAutomationRuleCommand(
                WorkspaceId, "Rule", "ItemMovedToGroup", "ChangeStatus", $$"""{"optionId":"{{Option}}"}""",
                BoardId, $$"""{"groupId":"{{foreignGroup}}"}"""),
            CancellationToken.None);

        await save.Should().ThrowAsync<NotFoundException>("a filter group of another board is not this board's");
        (await context.AutomationRules.CountAsync()).Should().Be(0);
    }
}
