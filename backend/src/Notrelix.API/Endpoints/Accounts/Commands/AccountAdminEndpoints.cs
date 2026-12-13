using Notrelix.API.Contracts.Accounts.Requests;
using Notrelix.API.Extensions;
using Notrelix.Application.Features.Accounts.Admin;

namespace Notrelix.API.Endpoints.Accounts.Commands;

/// <summary>Account administration: people, invitations, closing, region, routes and domain auto-join (every write carries the version it read).</summary>
public static class AccountAdminEndpoints
{
    public static IEndpointRouteBuilder MapAccountAdmin(this IEndpointRouteBuilder group)
    {
        group.MapAccountGet("/members", async (string? search, string? role, string? status, string? cursor, int? limit, ISender s) =>
                (await s.Send(new ListAccountMembersQuery(search, role, status, cursor, limit ?? ListAccountMembersQuery.DefaultLimit))).ToApiResult())
            .WithName("Accounts.ListMembers").WithTags("Accounts").WithSummary("List the account's people (Owner and Admin)");
        group.MapAccountPut("/members/{memberId:guid}/role", async (Guid memberId, ChangeAccountMemberRoleRequest r, ISender s) =>
                (await s.Send(new ChangeAccountMemberRoleCommand(memberId, r.Role, r.ExpectedVersion))).ToNoContentResult())
            .WithName("Accounts.ChangeMemberRole").WithTags("Accounts").WithSummary("Change a member's account role");
        group.MapAccountPut("/members/{memberId:guid}/status", async (Guid memberId, SetAccountMemberStatusRequest r, ISender s) =>
                (await s.Send(new SetAccountMemberStatusCommand(memberId, ParseAction(r.Action), r.ExpectedVersion))).ToNoContentResult())
            .WithName("Accounts.SetMemberStatus").WithTags("Accounts").WithSummary("Suspend, reactivate or remove a member");

        group.MapAccountPost("/members/{memberId:guid}/transfer-ownership", async (Guid memberId, TransferAccountOwnershipRequest r, ISender s) =>
                (await s.Send(new TransferAccountOwnershipCommand(memberId, r.KeepOwnerRole, r.ExpectedVersion, r.StepUpToken))).ToNoContentResult())
            .WithName("Accounts.TransferOwnership").WithTags("Accounts").WithSummary("Make another active member an Owner and optionally step down (Owner only, step-up)");

        group.MapAccountGet("/invitations", async (ISender s) => (await s.Send(new ListAccountInvitationsQuery())).ToApiResult())
            .WithName("Accounts.ListInvitations").WithTags("Accounts").WithSummary("List the pending account invitations");
        group.MapAccountPost("/invitations", async (InviteToAccountRequest r, ISender s) =>
                (await s.Send(new InviteToAccountCommand(r.Email, r.Role, r.ExpiryDays))).ToApiResult())
            .WithName("Accounts.InvitePerson").WithTags("Accounts").WithSummary("Invite a person to the account; the link token is returned once");
        group.MapAccountPost("/invitations/{invitationId:guid}/revoke", async (Guid invitationId, RevokeAccountInvitationRequest r, ISender s) =>
                (await s.Send(new RevokeAccountInvitationCommand(invitationId, r.ExpectedVersion))).ToNoContentResult())
            .WithName("Accounts.RevokeInvitation").WithTags("Accounts").WithSummary("Revoke a pending account invitation");

        group.MapAccountGet("/lifecycle", async (ISender s) => (await s.Send(new GetAccountCloseImpactQuery())).ToApiResult())
            .WithName("Accounts.GetLifecycle").WithTags("Accounts").WithSummary("Read what closing the account touches (Owner only)");
        group.MapAccountPost("/lifecycle/close", async (CloseAccountRequest r, ICurrentRequestContext c, ISender s) =>
                (await s.Send(new CloseAccountCommand(c.RequireAccountId(), r.ConfirmName, r.ExpectedVersion, r.StepUpToken))).ToNoContentResult())
            .WithName("Accounts.Close").WithTags("Accounts").WithSummary("Close the account (Owner only, step-up)");
        group.MapAccountPost("/lifecycle/reopen", async (ReopenAccountRequest r, ICurrentRequestContext c, ISender s) =>
                (await s.Send(new ReopenAccountCommand(c.RequireAccountId(), r.ExpectedVersion, r.StepUpToken, r.Reason))).ToNoContentResult())
            .WithName("Accounts.Reopen").WithTags("Accounts").WithSummary("Reopen a closed account inside its window (Owner only, step-up)");

        group.MapAccountGet("/region", async (ISender s) => (await s.Send(new GetAccountRegionQuery())).ToApiResult())
            .WithName("Accounts.GetRegion").WithTags("Accounts").WithSummary("Read the default data region and the supported list");
        group.MapAccountPut("/region", async (SetAccountDefaultRegionRequest r, ICurrentRequestContext c, ISender s) =>
                (await s.Send(new SetAccountDefaultRegionCommand(c.RequireAccountId(), r.RegionCode, r.ExpectedVersion))).ToNoContentResult())
            .WithName("Accounts.SetRegion").WithTags("Accounts").WithSummary("Set the default data region for new data");

        group.MapAccountGet("/routes", async (ISender s) => (await s.Send(new ListAccountRoutesQuery())).ToApiResult())
            .WithName("Accounts.ListRoutes").WithTags("Accounts").WithSummary("List the account's workspace routes");
        group.MapAccountPost("/routes", async (CreateAccountRouteRequest r, ISender s) =>
                (await s.Send(new CreateAccountRouteCommand(r.Slug, r.WorkspaceId, r.IsDefault))).ToApiResult())
            .WithName("Accounts.CreateRoute").WithTags("Accounts").WithSummary("Create a workspace route");
        group.MapAccountPost("/routes/{routeId:guid}/change", async (Guid routeId, ChangeAccountRouteRequest r, ISender s) =>
                (await s.Send(new ChangeAccountRouteCommand(routeId, ParseRouteChange(r.Change), r.WorkspaceId, r.ExpectedVersion))).ToNoContentResult())
            .WithName("Accounts.ChangeRoute").WithTags("Accounts").WithSummary("Link, unlink, make default or delete a route");

        group.MapAccountPut("/security-policy/sso/domains/{domainId:guid}/auto-join", async (Guid domainId, SetAccountDomainAutoJoinRequest r, ISender s) =>
                (await s.Send(new SetAccountDomainAutoJoinCommand(domainId, r.Enabled, r.ExpectedVersion))).ToNoContentResult())
            .WithName("Accounts.SetDomainAutoJoin").WithTags("Accounts").WithSummary("Turn domain auto-join on or off (Owner only)");

        // The invited person has no account in the request yet: signed in, not account-scoped.
        group.MapAuthenticatedPost("/invitations/accept", async (AcceptAccountInvitationRequest r, ISender s) =>
                (await s.Send(new AcceptAccountInvitationCommand(r.Token))).ToApiResult())
            .WithName("Accounts.AcceptInvitation").WithTags("Accounts").WithSummary("Accept an account invitation by link token");
        return group;
    }

    private static AccountMemberAction ParseAction(string action) =>
        Enum.TryParse<AccountMemberAction>(action, out var parsed) && Enum.IsDefined(parsed)
            ? parsed
            : throw new Notrelix.Application.Common.Exceptions.ValidationException("Choose Suspend, Reactivate or Remove.");

    private static AccountRouteChange ParseRouteChange(string change) =>
        Enum.TryParse<AccountRouteChange>(change, out var parsed) && Enum.IsDefined(parsed)
            ? parsed
            : throw new Notrelix.Application.Common.Exceptions.ValidationException("Choose Link, Unlink, MakeDefault or Delete.");
}
