using Notrelix.Application.Features.Integrations.Public.Commands;

namespace Notrelix.Application.Features.Integrations.Public.SlackMessaging;

/// <summary>
/// One Slack message an Automation step asks to post. The workspace and connection are the identities the rule names;
/// the operation identity (the execution) makes a replay of the same step post nothing again.
/// </summary>
public sealed record SlackMessageRequest(
    Guid WorkspaceId,
    Guid AccountId,
    Guid OperationId,
    Guid ConnectionId,
    string Channel,
    string Text);

/// <summary>
/// Integrations-owned outbound operation: post one message to a Slack channel through a workspace Slack connection.
/// Automation holds no Slack client; the outcome comes back as a semantic result (see <see cref="N8nWebhookDispatchResult"/>).
/// </summary>
public interface ISlackMessageActions
{
    Task<N8nWebhookDispatchResult> PostMessageAsync(SlackMessageRequest request, CancellationToken cancellationToken);
}
