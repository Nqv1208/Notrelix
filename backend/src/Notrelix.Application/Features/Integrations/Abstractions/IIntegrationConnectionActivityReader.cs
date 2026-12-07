namespace Notrelix.Application.Features.Integrations.Abstractions;

/// <summary>
/// One row of a connection's activity: the audit action the backend recorded for it, its outcome and severity and when.
/// It carries no actor, token, provider response or metadata: the action code is the whole description.
/// </summary>
public sealed record IntegrationActivityEntryDto(Guid Id, string Action, string Outcome, string Severity, DateTimeOffset OccurredAt);

/// <summary>
/// Reads the audit rows recorded against one connection, newest first (the keyset is occurred-at then id). Rows are
/// matched by workspace and by the connection's resource identity, so another workspace's rows are never returned.
/// </summary>
public interface IIntegrationConnectionActivityReader
{
    Task<IReadOnlyList<IntegrationActivityEntryDto>> ReadAsync(
        Guid workspaceId,
        Guid connectionId,
        DateTimeOffset? afterOccurredAt,
        Guid? afterId,
        int take,
        CancellationToken cancellationToken);
}
