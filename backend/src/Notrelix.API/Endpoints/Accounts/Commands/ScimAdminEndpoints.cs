using Notrelix.API.Extensions;
using Notrelix.API.Contracts.Accounts.Requests;
using Notrelix.Application.Features.Accounts.Scim.Commands;
using Notrelix.Application.Features.Accounts.Scim.Queries;

namespace Notrelix.API.Endpoints.Accounts.Commands;

public static class ScimAdminEndpoints
{
    public static IEndpointRouteBuilder MapAccountScim(this IEndpointRouteBuilder group)
    {
        group.MapAccountGet("/security-policy/scim", GetAsync)
            .WithName("Accounts.GetScim").WithTags("Accounts")
            .WithSummary("Read the account's directory provisioning setup (never returns the token)");
        group.MapAccountPost("/security-policy/scim/token", IssueAsync)
            .WithName("Accounts.IssueScimToken").WithTags("Accounts")
            .WithSummary("Turn directory provisioning on, or rotate its token; the token is returned once");
        group.MapAccountDelete("/security-policy/scim/token", RevokeAsync)
            .WithName("Accounts.RevokeScimToken").WithTags("Accounts")
            .WithSummary("Revoke the directory token");
        group.MapAccountPut("/security-policy/scim/workspaces", SetWorkspacesAsync)
            .WithName("Accounts.SetScimWorkspaces").WithTags("Accounts")
            .WithSummary("Choose the workspaces and role of provisioned people");
        return group;
    }

    private static string BaseUrl(HttpRequest http) => $"{http.Scheme}://{http.Host}{http.PathBase}/scim/v2";

    private static async Task<IResult> GetAsync(ISender sender, HttpRequest http)
    {
        var result = await sender.Send(new GetScimDirectoryQuery());
        if (!result.Succeeded) return result.ToApiResult();
        return Results.Ok(result.Data! with { BaseUrl = BaseUrl(http) });
    }

    private static async Task<IResult> IssueAsync(ISender sender, HttpRequest http)
    {
        var result = await sender.Send(new IssueScimTokenCommand());
        if (!result.Succeeded) return result.ToApiResult();
        http.HttpContext.Response.Headers.CacheControl = "no-store";
        return Results.Ok(result.Data! with { BaseUrl = BaseUrl(http) });
    }

    private static async Task<IResult> RevokeAsync(ISender sender) =>
        (await sender.Send(new RevokeScimTokenCommand())).ToNoContentResult();

    private static async Task<IResult> SetWorkspacesAsync(SetScimWorkspacesRequest request, ISender sender) =>
        (await sender.Send(new SetScimWorkspacesCommand(request.WorkspaceIds, request.Role))).ToNoContentResult();
}
