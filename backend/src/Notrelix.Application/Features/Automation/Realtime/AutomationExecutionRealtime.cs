using System.Text.Json;
using Notrelix.Application.Common.Realtime.Gateway;
using Notrelix.Application.Events.Automation;
using Notrelix.Application.Features.Automation.Abstractions;

namespace Notrelix.Application.Features.Automation.Realtime;

/// <summary>
/// The Automation run fact as a realtime frame. A run log is read on a Board's settings, so the frame goes to the Board stream
/// of the rule's Board: the gateway has already authorized that subscription per Board, and nobody else receives it. The frame is
/// notify-only (no payload, no error text, no item data); viewers read the run log again over REST, where the Manager permission
/// is checked again. A rule of the whole workspace (no Board) has no Board stream and sends nothing.
/// </summary>
public sealed class AutomationExecutionRealtime
{
    public const string EventPrefix = "automation.execution.";
    public const string PayloadContract = "automation.execution.v1";

    private static readonly JsonElement EmptyPayload = JsonSerializer.SerializeToElement(new { });

    private readonly IAutomationDbContext _context;

    public AutomationExecutionRealtime(IAutomationDbContext context) => _context = context;

    public async Task<RealtimeResourceChangedV1?> FrameAsync(AutomationExecutionChangedV1 fact, CancellationToken cancellationToken)
    {
        if (fact.WorkspaceId is not { } workspaceId) return null;

        var boardId = await _context.AutomationRules
            .Where(rule => rule.Id == fact.RuleId && rule.WorkspaceId == workspaceId)
            .Select(rule => rule.BoardId)
            .FirstOrDefaultAsync(cancellationToken);
        if (boardId is not { } id) return null;

        var scope = new RealtimeScope(RealtimeScopeKind.Board, id);
        return new RealtimeResourceChangedV1(
            Guid.CreateVersion7(),
            fact.AccountId,
            workspaceId,
            null,
            fact.CorrelationId,
            fact.EventId,
            fact.OccurredAt,
            scope.Topic.Namespace,
            scope.Topic.ResourceKind,
            id,
            scope.StreamKey,
            RealtimeStreamClock.Next(fact.OccurredAt),
            EventPrefix + fact.Change,
            PayloadContract,
            EmptyPayload);
    }
}
