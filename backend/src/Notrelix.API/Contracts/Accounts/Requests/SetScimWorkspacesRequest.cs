namespace Notrelix.API.Contracts.Accounts.Requests;

public sealed record SetScimWorkspacesRequest(IReadOnlyList<Guid> WorkspaceIds, string Role);
