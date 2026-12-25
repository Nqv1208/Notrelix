namespace Notrelix.Application.Features.Workspaces.Public.Settings;

/// <summary>
/// The time zone a Workspace keeps its days in. Other contexts ask here when they need the day of a moment (an
/// Item's due time) as every member of the Workspace sees it.
/// </summary>
public interface IWorkspaceTimeZoneFacts
{
    /// <summary>The IANA zone of the Workspace; the product's default when it has set none or the caller cannot read it.</summary>
    Task<string> GetAsync(Guid workspaceId, CancellationToken cancellationToken);
}
