using Notrelix.Application.Features.Workspaces.Abstractions;
using Notrelix.Application.Features.Workspaces.Public.Settings;

namespace Notrelix.Application.Features.Workspaces.Settings.Services;

/// <summary>Producer-owned implementation of <see cref="IWorkspaceTimeZoneFacts"/>.</summary>
public sealed class WorkspaceTimeZoneFacts(IWorkspaceDbContext context) : IWorkspaceTimeZoneFacts
{
    public async Task<string> GetAsync(Guid workspaceId, CancellationToken cancellationToken) =>
        await context.Workspaces.AsNoTracking()
            .Where(w => w.Id == workspaceId)
            .Select(w => w.Settings.TimeZone)
            .FirstOrDefaultAsync(cancellationToken)
        ?? WorkspaceProfile.DefaultTimeZone;
}
