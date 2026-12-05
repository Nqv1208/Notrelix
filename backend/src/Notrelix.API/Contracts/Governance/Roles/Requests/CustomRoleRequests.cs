namespace Notrelix.API.Contracts.Governance.Roles.Requests;

public record CreateCustomRoleRequest(
    string Name,
    string? Description,
    string BaseRole,
    IReadOnlyList<string>? AddedActions = null,
    IReadOnlyList<string>? RemovedActions = null);

public record UpdateCustomRoleRequest(
    long ExpectedVersion,
    string Name,
    string? Description,
    IReadOnlyList<string>? AddedActions = null,
    IReadOnlyList<string>? RemovedActions = null);

/// <param name="MoveToBase">Holders leave the custom role and return to their built-in role; excludes MoveToRoleId.</param>
public record ArchiveCustomRoleRequest(long ExpectedVersion, Guid? MoveToRoleId = null, bool MoveToBase = false);

public record AssignCustomRoleRequest(Guid RoleId);
