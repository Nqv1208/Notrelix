using Notrelix.Application.Features.Integrations.Execution;

namespace Notrelix.Application.Features.Integrations.Repositories;

/// <summary><paramref name="Listening"/> is false when the connection behind the link can no longer run; its events are not offered.</summary>
public sealed record RepositoryLinkDto(
    Guid Id, Guid ConnectionId, string Repository, bool Listening, IReadOnlyList<string> Events, DateTimeOffset CreatedAt,
    Guid? BoardId, string? SyncStoppedReason,
    bool Importing, int ImportedCount, string? ImportError, DateTimeOffset? ImportFinishedAt);

internal static class RepositoryLinkMapper
{
    public static RepositoryLinkDto ToDto(RepositoryLink link, bool listening) => new(
        link.Id, link.ConnectionId, link.Repository, listening,
        listening ? RepositoryEventKinds.All : [], link.CreatedAt,
        link.BoardId,
        link.BoardId is null ? null : listening ? link.SyncStoppedReason : IntegrationExecutionPrincipal.ConnectionNotUsable,
        listening && link.ImportPage is not null, link.ImportedCount, link.ImportError, link.ImportFinishedAt);
}
