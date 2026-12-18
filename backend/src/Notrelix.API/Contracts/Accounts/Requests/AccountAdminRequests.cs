namespace Notrelix.API.Contracts.Accounts.Requests;

public sealed record ChangeAccountMemberRoleRequest(string Role, long ExpectedVersion);

/// <summary><c>action</c> is Suspend, Reactivate or Remove.</summary>
public sealed record SetAccountMemberStatusRequest(string Action, long ExpectedVersion);

public sealed record InviteToAccountRequest(string Email, string Role, int? ExpiryDays);

public sealed record RevokeAccountInvitationRequest(long ExpectedVersion);

public sealed record AcceptAccountInvitationRequest(string Token);

public sealed record TransferAccountOwnershipRequest(bool KeepOwnerRole, long ExpectedVersion, string StepUpToken);
public sealed record CloseAccountRequest(string ConfirmName, long ExpectedVersion, string StepUpToken);

public sealed record ReopenAccountRequest(long ExpectedVersion, string StepUpToken, string? Reason);

public sealed record SetAccountDefaultRegionRequest(string RegionCode, long ExpectedVersion);

public sealed record CreateAccountRouteRequest(string Slug, Guid? WorkspaceId, bool IsDefault);

/// <summary><c>change</c> is Link (with <c>workspaceId</c>), Unlink, MakeDefault or Delete.</summary>
public sealed record ChangeAccountRouteRequest(string Change, Guid? WorkspaceId, long ExpectedVersion);

public sealed record SetAccountDomainAutoJoinRequest(bool Enabled, long ExpectedVersion);
public sealed record CreateAccountRequest(string Name, string? Slug, string? LegalName);
