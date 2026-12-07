using Notrelix.Application.Events.WorkManagement;
using Notrelix.Application.Features.Automation.Rules.Services;

namespace Notrelix.Infrastructure.Messaging.Consumers.Automation;

/// <summary>
/// UC-AUT-E06: thin inbound adapters for the Work Management board archive facts. Each extracts the authoritative
/// scope and delegates to <see cref="AutomationBoardLifecycle"/>; the consumers own no Automation semantics.
/// </summary>
[OrderingNotApplicable("Pausing a board's Active rules is an idempotent per-message convergence (a rule already paused is no longer Active); no later fact supersedes an earlier one for the same board.")]
public sealed class BoardArchivedAutomationConsumer : IConsumer<BoardArchivedIntegrationEvent>
{
    private readonly AutomationBoardLifecycle _lifecycle;

    public BoardArchivedAutomationConsumer(AutomationBoardLifecycle lifecycle) => _lifecycle = lifecycle;

    public Task Consume(ConsumeContext<BoardArchivedIntegrationEvent> context) =>
        _lifecycle.OnBoardArchivedAsync(
            context.Message.AccountId ?? throw MissingScope(),
            context.Message.WorkspaceId ?? throw MissingScope(),
            context.Message.BoardId,
            context.CancellationToken);

    private static InvalidOperationException MissingScope() =>
        new("The board fact carried no tenant scope; the tenant envelope is authoritative.");
}

[OrderingNotApplicable("Resuming the rules an archive paused is an idempotent per-message convergence (a resumed rule is no longer paused); no later fact supersedes an earlier one for the same board.")]
public sealed class BoardUnarchivedAutomationConsumer : IConsumer<BoardUnarchivedIntegrationEvent>
{
    private readonly AutomationBoardLifecycle _lifecycle;

    public BoardUnarchivedAutomationConsumer(AutomationBoardLifecycle lifecycle) => _lifecycle = lifecycle;

    public Task Consume(ConsumeContext<BoardUnarchivedIntegrationEvent> context) =>
        _lifecycle.OnBoardUnarchivedAsync(
            context.Message.AccountId ?? throw MissingScope(),
            context.Message.WorkspaceId ?? throw MissingScope(),
            context.Message.BoardId,
            context.CancellationToken);

    private static InvalidOperationException MissingScope() =>
        new("The board fact carried no tenant scope; the tenant envelope is authoritative.");
}
