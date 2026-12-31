namespace Notrelix.Application.Features.Accounts.Scim;

public sealed record ScimWorkspaceDto(Guid Id, string Name);

public sealed record ScimFailureDto(DateTimeOffset At, string Message);

/// <summary>
/// The Account's directory as its administrators see it. It never carries the token. <paramref name="PlanIncluded"/> is null
/// when Billing cannot answer. <paramref name="BaseUrl"/> is filled by the host.
/// </summary>
public sealed record ScimDirectoryDto(
    bool On,
    bool? PlanIncluded,
    bool HasVerifiedDomain,
    DateTimeOffset? LastSyncAt,
    IReadOnlyList<Guid> DefaultWorkspaceIds,
    string DefaultWorkspaceRole,
    IReadOnlyList<ScimWorkspaceDto> Workspaces,
    IReadOnlyList<ScimFailureDto> RecentFailures,
    string BaseUrl = "");

/// <summary>The token is in this one answer and nowhere else.</summary>
public sealed record ScimTokenDto(string Token, string BaseUrl = "")
{
    public override string ToString() => "ScimTokenDto";
}

