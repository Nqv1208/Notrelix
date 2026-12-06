namespace Notrelix.API.Contracts.Governance.ShareLinks.Requests;

/// <param name="AccessMode"><c>WorkspaceOnly</c> (the default) or <c>Public</c>: a page link anyone can read without signing in.</param>
public record CreateShareLinkRequest(string Level, DateTime? ExpiresAt = null, string? AccessMode = null);
