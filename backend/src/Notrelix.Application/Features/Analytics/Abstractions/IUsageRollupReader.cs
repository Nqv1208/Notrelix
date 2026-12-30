namespace Notrelix.Application.Features.Analytics.Abstractions;

/// <summary>Reads the daily usage rollup of the current Workspace.</summary>
public interface IUsageRollupReader
{
    /// <summary>Members added per day from <paramref name="from"/>; a day without a rollup row is absent.</summary>
    Task<IReadOnlyList<(DateOnly Day, int Added)>> MembersAddedAsync(Guid workspaceId, DateOnly from, CancellationToken cancellationToken);
}
