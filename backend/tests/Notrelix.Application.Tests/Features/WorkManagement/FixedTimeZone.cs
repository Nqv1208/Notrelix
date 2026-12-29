using Notrelix.Application.Features.Workspaces.Public.Settings;

namespace Notrelix.Application.Tests.Features.WorkManagement;

/// <summary>Every Workspace of a test keeps its days in one time zone.</summary>
public sealed class FixedTimeZone(string timeZone) : IWorkspaceTimeZoneFacts
{
    public Task<string> GetAsync(Guid workspaceId, CancellationToken cancellationToken) => Task.FromResult(timeZone);
}
