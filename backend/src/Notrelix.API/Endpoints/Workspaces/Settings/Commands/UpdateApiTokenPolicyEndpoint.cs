using Notrelix.API.Contracts.Workspaces.Settings.Requests;
using Notrelix.API.Extensions;
using Notrelix.Application.Features.Workspaces.Settings.Commands.UpdateApiTokenPolicy;

namespace Notrelix.API.Endpoints.Workspaces.Settings.Commands;

public static class UpdateApiTokenPolicyEndpoint
{
    public static IEndpointRouteBuilder MapUpdateApiTokenPolicy(this IEndpointRouteBuilder group)
    {
        group.MapWorkspacePut("/api-token-policy", HandleAsync)
            .WithName("Workspaces.Settings.UpdateApiTokenPolicy")
            .WithTags("Workspaces.Settings")
            .WithSummary("Set the maximum lifetime of new API tokens (Owner only)");
        return group;
    }

    private static async Task<IResult> HandleAsync(
        Guid workspaceId,
        UpdateApiTokenPolicyRequest request,
        ISender sender)
    {
        var result = await sender.Send(new UpdateApiTokenPolicyCommand(
            workspaceId,
            request.MaxLifetimeDays,
            request.ExpectedVersion));
        return result.ToNoContentResult();
    }
}
