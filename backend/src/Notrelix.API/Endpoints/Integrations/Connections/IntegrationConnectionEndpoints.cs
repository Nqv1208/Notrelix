using Notrelix.API.Contracts.Integrations.Connections;
using Notrelix.API.Extensions;
using Notrelix.Application.Common.Exceptions;
using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Integrations.Abstractions;
using Notrelix.Application.Features.Integrations.Connections;
using Notrelix.Application.Features.Integrations.Connections.Commands.ChangeConnectionAddress;
using Notrelix.Application.Features.Integrations.Connections.Commands.CompleteIntegrationAuthorization;
using Notrelix.Application.Features.Integrations.Connections.Commands.ConnectWebhook;
using Notrelix.Application.Features.Integrations.Connections.Commands.DisconnectIntegration;
using Notrelix.Application.Features.Integrations.Connections.Commands.PauseIntegration;
using Notrelix.Application.Features.Integrations.Connections.Commands.RegenerateWebhookSecret;
using Notrelix.Application.Features.Integrations.Connections.Commands.ResumeIntegration;
using Notrelix.Application.Features.Integrations.Connections.Commands.TestIntegration;
using Notrelix.Application.Features.Integrations.Connections.Queries.ListIntegrations;
using Notrelix.Application.Features.Integrations.Connections.Queries.GetIntegrationConnection;
using Notrelix.Application.Features.Integrations.Connections.Queries.GetConnectionUsedBy;
using Notrelix.Application.Features.Integrations.Connections.Queries.GetIntegrationDisconnectImpact;
using Notrelix.Application.Features.Integrations.Connections.Queries.ListConnectionActivity;
using Notrelix.Application.Features.Integrations.Connections.Queries.ListConnectionDeliveryLog;
using Notrelix.Application.Features.Integrations.Connections.Queries.StartIntegrationAuthorization;

namespace Notrelix.API.Endpoints.Integrations.Connections;

/// <summary>The workspace's integrations: catalog, connections, the OAuth redirect flow and the outgoing webhook.</summary>
public static class IntegrationConnectionEndpoints
{
    public static IEndpointRouteBuilder AddIntegrationConnectionEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app
            .MapGroup("/api/v1/workspaces/{workspaceId:guid}/integrations")
            .WithTags("Integrations")
            .WithOpenApi();

        group.MapWorkspaceGet("/", ListAsync)
            .WithName("Integrations.Connections.List")
            .WithSummary("List the integration catalog and the workspace's connections")
            .Produces<IntegrationsOverviewDto>();

        group.MapWorkspaceGet("/{provider}/authorize", AuthorizeAsync)
            .WithName("Integrations.Connections.Authorize")
            .WithSummary("The provider's authorization page for the workspace (OAuth redirect flow)")
            .Produces<IntegrationAuthorizationDto>();

        group.MapWorkspaceGet("/{connectionId:guid}", GetAsync)
            .WithName("Integrations.Connections.Get")
            .WithSummary("Read one connection in detail: status, last success and error, address and granted scopes")
            .Produces<IntegrationConnectionDetailDto>();

        group.MapWorkspaceGet("/{connectionId:guid}/deliveries", ListDeliveriesAsync)
            .WithName("Integrations.Connections.ListDeliveries")
            .WithSummary("The delivery log of an outgoing webhook connection, newest first (cursor page, default 50, max 200)")
            .Produces<CursorPage<OutboundDeliveryLogEntryDto>>();

        group.MapWorkspaceGet("/{connectionId:guid}/activity", ListActivityAsync)
            .WithName("Integrations.Connections.ListActivity")
            .WithSummary("The activity of one connection, newest first (cursor page, default 50, max 200); history outlives a disconnect")
            .Produces<CursorPage<IntegrationActivityEntryDto>>();

        group.MapWorkspaceGet("/{connectionId:guid}/used-by", UsedByAsync)
            .WithName("Integrations.Connections.UsedBy")
            .WithSummary("The Automation rules that use one connection, with their scope, status and the person each runs as")
            .Produces<IntegrationConnectionUsedByDto>();

        group.MapWorkspaceGet("/{connectionId:guid}/disconnect-impact", DisconnectImpactAsync)
            .WithName("Integrations.Connections.DisconnectImpact")
            .WithSummary("What a disconnect stops (rules, queued runs, held deliveries) and what stays (created calendar links)")
            .Produces<IntegrationDisconnectImpactDto>();

        group.MapWorkspacePost("/webhooks", ConnectWebhookAsync)
            .WithName("Integrations.Webhooks.Connect")
            .WithSummary("Connect an outgoing webhook; the generated signing secret is returned once")
            .Produces<CreatedWebhookConnectionDto>(StatusCodes.Status201Created);

        group.MapWorkspacePost("/{connectionId:guid}/pause", PauseAsync)
            .WithName("Integrations.Connections.Pause")
            .WithSummary("Pause a connection")
            .Produces<IntegrationConnectionDto>();

        group.MapWorkspacePost("/{connectionId:guid}/resume", ResumeAsync)
            .WithName("Integrations.Connections.Resume")
            .WithSummary("Resume a paused connection")
            .Produces<IntegrationConnectionDto>();

        group.MapWorkspacePost("/{connectionId:guid}/test", TestAsync)
            .WithName("Integrations.Connections.Test")
            .WithSummary("Send a test delivery to an outgoing webhook")
            .Produces<IntegrationTestDto>();

        group.MapWorkspacePost("/{connectionId:guid}/secret", RegenerateSecretAsync)
            .WithName("Integrations.Webhooks.RegenerateSecret")
            .WithSummary("Regenerate an outgoing webhook's signing secret; the new secret is returned once and the old one stops signing")
            .Produces<RegeneratedWebhookSecretDto>();

        group.MapWorkspacePut("/{connectionId:guid}/webhook-address", ChangeConnectionAddressAsync)
            .WithName("Integrations.Webhooks.ChangeAddress")
            .WithSummary("Change the address of an outgoing webhook after the same address check as connecting; the signing secret is unchanged")
            .Produces<IntegrationConnectionDto>();

        group.MapWorkspaceDelete("/{connectionId:guid}", DisconnectAsync)
            .WithName("Integrations.Connections.Disconnect")
            .WithSummary("Disconnect a connection")
            .Produces(StatusCodes.Status204NoContent);

        app.MapAuthenticatedGet("/api/v1/integrations/{provider}/callback", CallbackAsync)
            .WithTags("Integrations")
            .WithName("Integrations.Connections.Callback")
            .WithSummary("Where the provider sends the member back; redirects to the app with the outcome")
            .Produces(StatusCodes.Status302Found)
            .WithOpenApi();

        return app;
    }

    private static async Task<IResult> ListAsync(Guid workspaceId, ISender sender)
        => (await sender.Send(new ListIntegrationsQuery(workspaceId))).ToApiResult();

    private static async Task<IResult> GetAsync(Guid workspaceId, Guid connectionId, ISender sender)
        => (await sender.Send(new GetIntegrationConnectionQuery(workspaceId, connectionId))).ToApiResult();

    private static async Task<IResult> ListDeliveriesAsync(
        Guid workspaceId, Guid connectionId, string? cursor, int? limit, ISender sender)
        => (await sender.Send(new ListConnectionDeliveryLogQuery(workspaceId, connectionId, cursor, limit))).ToApiResult();

    private static async Task<IResult> ListActivityAsync(
        Guid workspaceId, Guid connectionId, string? cursor, int? limit, ISender sender)
        => (await sender.Send(new ListConnectionActivityQuery(workspaceId, connectionId, cursor, limit))).ToApiResult();

    private static async Task<IResult> UsedByAsync(Guid workspaceId, Guid connectionId, ISender sender)
        => (await sender.Send(new GetConnectionUsedByQuery(workspaceId, connectionId))).ToApiResult();

    private static async Task<IResult> DisconnectImpactAsync(Guid workspaceId, Guid connectionId, ISender sender)
        => (await sender.Send(new GetIntegrationDisconnectImpactQuery(workspaceId, connectionId))).ToApiResult();

    private static async Task<IResult> AuthorizeAsync(
        Guid workspaceId, string provider, bool? acceptAccountChange, HttpRequest request, IConfiguration configuration, ISender sender)
        => (await sender.Send(new StartIntegrationAuthorizationQuery(
            workspaceId, provider, CallbackBaseUrl(request, configuration), acceptAccountChange == true))).ToApiResult();

    private static async Task<IResult> ConnectWebhookAsync(Guid workspaceId, ConnectWebhookRequest body, ISender sender)
    {
        var result = await sender.Send(new ConnectWebhookCommand(workspaceId, body.Url));
        return result.Succeeded
            ? result.ToCreatedResult($"/api/v1/workspaces/{workspaceId}/integrations/{result.Data!.Connection.Id}")
            : result.ToApiResult();
    }

    private static async Task<IResult> PauseAsync(Guid workspaceId, Guid connectionId, ISender sender)
        => (await sender.Send(new PauseIntegrationCommand(workspaceId, connectionId))).ToApiResult();

    private static async Task<IResult> ResumeAsync(Guid workspaceId, Guid connectionId, ISender sender)
        => (await sender.Send(new ResumeIntegrationCommand(workspaceId, connectionId))).ToApiResult();

    private static async Task<IResult> TestAsync(Guid workspaceId, Guid connectionId, ISender sender)
        => (await sender.Send(new TestIntegrationCommand(workspaceId, connectionId))).ToApiResult();

    private static async Task<IResult> RegenerateSecretAsync(
        Guid workspaceId, Guid connectionId, RegenerateWebhookSecretRequest body, ISender sender)
        => (await sender.Send(new RegenerateWebhookSecretCommand(workspaceId, connectionId, body.ExpectedVersion))).ToApiResult();

    private static async Task<IResult> ChangeConnectionAddressAsync(
        Guid workspaceId, Guid connectionId, ChangeConnectionAddressRequest body, ISender sender)
        => (await sender.Send(new ChangeConnectionAddressCommand(workspaceId, connectionId, body.Url, body.ExpectedVersion))).ToApiResult();

    private static async Task<IResult> DisconnectAsync(Guid workspaceId, Guid connectionId, ISender sender)
        => (await sender.Send(new DisconnectIntegrationCommand(workspaceId, connectionId))).ToNoContentResult();

    private static async Task<IResult> CallbackAsync(
        string provider,
        string? code,
        string? state,
        string? error,
        IConfiguration configuration,
        IIntegrationOAuthStateProtector stateProtector,
        ISender sender)
    {
        var appBase = (configuration["Frontend:AppBaseUrl"] ?? "/").TrimEnd('/');
        var named = string.IsNullOrEmpty(state) ? null : stateProtector.Unprotect(state);
        if (named is null) return Results.Redirect($"{appBase}/");

        var page = $"{appBase}/workspaces/{named.WorkspaceId}/integrations";
        if (!string.IsNullOrEmpty(error) || string.IsNullOrEmpty(code))
        {
            return Results.Redirect($"{page}?error=refused");
        }

        Result<IntegrationConnectionDto> result;
        try
        {
            result = await sender.Send(new CompleteIntegrationAuthorizationCommand(named.WorkspaceId, provider, code, state!));
        }
        catch (Exception refused) when (refused is UnprocessableException or ForbiddenException or BillingUnavailableException)
        {
            // The plan refused the new connection after the member came back from the provider; the page gets its generic failure line, not a problem body.
            return Results.Redirect($"{page}?error=failed");
        }

        if (result.Succeeded) return Results.Redirect($"{page}?connected={Uri.EscapeDataString(named.ProviderKey)}");

        // A different provider account than before: nothing was stored, the page asks the member to confirm and starts again.
        return IntegrationAccountChange.TryRead(result) is { } change
            ? Results.Redirect(
                $"{page}?error=account-changed&provider={Uri.EscapeDataString(named.ProviderKey)}"
                + $"&previous={Uri.EscapeDataString(change.Previous)}&next={Uri.EscapeDataString(change.Next)}")
            : Results.Redirect($"{page}?error=failed");
    }

    private static string CallbackBaseUrl(HttpRequest request, IConfiguration configuration)
        => configuration["Integrations:PublicApiBaseUrl"] is { Length: > 0 } configured
            ? configured
            : $"{request.Scheme}://{request.Host}";
}
