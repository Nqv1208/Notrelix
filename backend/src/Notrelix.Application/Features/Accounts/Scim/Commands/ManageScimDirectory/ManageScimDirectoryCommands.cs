using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Accounts.Abstractions;
using Notrelix.Application.Features.Accounts.Audit;
using Notrelix.Application.Features.Billing.Public.Facts;
using Notrelix.Application.Features.Workspaces.Public.Lifecycle;
using Notrelix.Domain.Accounts.Audit;
using Notrelix.Domain.Accounts.Domains;
using Notrelix.Domain.Accounts.Scim;

namespace Notrelix.Application.Features.Accounts.Scim.Commands;

/// <summary>Turns provisioning on, or replaces the token of a running directory (the old one stops at once).</summary>
public sealed record IssueScimTokenCommand
    : ICommand<Result<ScimTokenDto>>, IWriteRequest, IAuthenticatedRequest, IAccountRequest, IRequirePermission
{
    public PermissionAction Action => PermissionAction.ManageAccountSecurity;
    public ResourceRef? Resource => null;
}

/// <summary>Revokes the token: the directory can do nothing until a new one is issued. People keep their access.</summary>
public sealed record RevokeScimTokenCommand
    : ICommand<Result>, IWriteRequest, IAuthenticatedRequest, IAccountRequest, IRequirePermission
{
    public PermissionAction Action => PermissionAction.ManageAccountSecurity;
    public ResourceRef? Resource => null;
}

public sealed record SetScimWorkspacesCommand(IReadOnlyList<Guid> WorkspaceIds, string Role)
    : ICommand<Result>, IWriteRequest, IAuthenticatedRequest, IAccountRequest, IRequirePermission
{
    public PermissionAction Action => PermissionAction.ManageAccountSecurity;
    public ResourceRef? Resource => null;
}

public sealed class SetScimWorkspacesCommandValidator : AbstractValidator<SetScimWorkspacesCommand>
{
    public SetScimWorkspacesCommandValidator()
    {
        RuleFor(x => x.WorkspaceIds).NotNull().Must(ids => ids is null || ids.Count <= 50).WithMessage("Choose at most 50 workspaces.");
        RuleFor(x => x.Role).Must(r => r is "Member" or "Viewer").WithMessage("A directory grants Member or Viewer only.");
    }
}

public sealed class IssueScimTokenCommandHandler(
    IAccountDbContext context, ICurrentRequestContext request, IBillingCapabilityFacts billing, AccountAdminChangeLog changes)
    : IRequestHandler<IssueScimTokenCommand, Result<ScimTokenDto>>
{
    public async Task<Result<ScimTokenDto>> Handle(IssueScimTokenCommand command, CancellationToken ct)
    {
        var accountId = request.RequireAccountId();
        var directory = await context.ScimDirectories.FirstOrDefaultAsync(d => d.AccountId == accountId, ct);

        // Rotating a running directory keeps deprovisioning working, so only turning it on asks the plan and the domain.
        if (directory is not { Status: "Active", BearerTokenHash: not null })
        {
            if (!await AccountScimPlan.IsIncludedAsync(billing, accountId, ct))
                throw new ForbiddenException("Directory provisioning is part of the Enterprise plan.", AccessDenialCodes.FeatureNotEnabled);
            if (!await context.AccountDomains.AnyAsync(
                    d => d.AccountId == accountId && d.VerificationStatus == DomainVerificationStatus.Verified, ct))
                throw new ConflictException("Verify a domain first: a directory can only add people of a verified domain.", "accounts.scim.domain-required");
        }

        if (directory is null)
        {
            directory = ScimDirectory.Create(accountId, "SCIM");
            context.ScimDirectories.Add(directory);
        }

        var token = ScimTokens.Create();
        directory.Enable();
        directory.UpdateCredentials(ScimTokens.Hash(token));
        changes.Record(accountId, AccountAdminChangeKinds.DirectoryTokenIssued, "A directory token was issued");
        return Result<ScimTokenDto>.Success(new ScimTokenDto(token));
    }
}

public sealed class RevokeScimTokenCommandHandler(IAccountDbContext context, ICurrentRequestContext request, AccountAdminChangeLog changes)
    : IRequestHandler<RevokeScimTokenCommand, Result>
{
    public async Task<Result> Handle(RevokeScimTokenCommand command, CancellationToken ct)
    {
        var accountId = request.RequireAccountId();
        var directory = await context.ScimDirectories.FirstOrDefaultAsync(d => d.AccountId == accountId, ct);
        if (directory?.BearerTokenHash is null) return Result.Success();

        directory.Disable();
        directory.UpdateCredentials(null);
        changes.Record(accountId, AccountAdminChangeKinds.DirectoryTokenRevoked, "The directory token was revoked");
        return Result.Success();
    }
}

public sealed class SetScimWorkspacesCommandHandler(
    IAccountDbContext context, ICurrentRequestContext request, IAccountWorkspaceFacts workspaces, AccountAdminChangeLog changes)
    : IRequestHandler<SetScimWorkspacesCommand, Result>
{
    public async Task<Result> Handle(SetScimWorkspacesCommand command, CancellationToken ct)
    {
        var accountId = request.RequireAccountId();
        var directory = await context.ScimDirectories.FirstOrDefaultAsync(d => d.AccountId == accountId, ct)
            ?? throw new ConflictException("Turn directory provisioning on first.", "accounts.scim.off");
        var live = (await workspaces.ListAsync(accountId, ct)).Where(w => w.Status == "Active").Select(w => w.Id).ToHashSet();
        if (command.WorkspaceIds.Any(id => !live.Contains(id)))
            throw new NotFoundException("Workspace", command.WorkspaceIds.First(id => !live.Contains(id)));

        directory.SetWorkspaceDefaults(command.WorkspaceIds, command.Role);
        changes.Record(accountId, AccountAdminChangeKinds.DirectorySettingsChanged,
            $"Directory adds people to {directory.DefaultWorkspaceIds.Length} workspace(s) as {command.Role}");
        return Result.Success();
    }
}
