using System.Diagnostics;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Notrelix.API.ErrorHandling;
using Notrelix.API.Extensions;
using Notrelix.API.Middleware;
using Notrelix.API.RateLimiting;
using Notrelix.Application.Features.Integrations.Calendar.Commands.ConnectCalendar;
using Notrelix.Application.Features.Integrations.Calendar.Commands.DisconnectCalendar;
using Notrelix.API.Contracts.Integrations.Calendar.Requests;
using Notrelix.Application.Features.Integrations.Calendar.Commands.HandleCalendarWebhook;
using Notrelix.Application.Features.Integrations.Calendar.Commands.PushItemToCalendar;
using Notrelix.Application.Features.Integrations.Calendar.Commands.TriggerCalendarSync;
using Notrelix.Application.Features.Integrations.Calendar.DTOs;
using Notrelix.Application.Features.Integrations.Calendar.Queries.ListCalendarIntegrations;
using Notrelix.Application.Features.Integrations.Calendar.Queries.ListItemCalendarLinks;
using Notrelix.Application.Features.Integrations.Calendar.Queries.ListProviderCalendars;

namespace Notrelix.API.Endpoints.Integrations.Calendar;

public static class CalendarEndpoints
{
    private static IResult BoundaryProblem(string errorCode, string title, string detail, int status, HttpRequest request)
    {
        var problem = new ProblemDetails
        {
            Type = $"https://docs.notrelix.com/problems/{errorCode}",
            Title = title,
            Detail = detail,
            Status = status,
            Instance = request.Path,
        };

        problem.Extensions["errorCode"] = errorCode;
        problem.Extensions["traceId"] = Activity.Current?.Id ?? "unknown";

        return Results.Problem(problem);
    }

    public static IEndpointRouteBuilder AddCalendarEndpoints(this IEndpointRouteBuilder app)
    {
        var workspaceGroup = app
            .MapGroup("/api/v1/workspaces/{workspaceId:guid}/calendar")
            .WithTags("Integrations.Calendar")
            .WithOpenApi();

        workspaceGroup.MapResourcePost("/connections", ConnectAsync)
            .WithIdempotencyKey()
            .WithName("Integrations.Calendar.Connect")
            .WithSummary("Bind a provider calendar to an Active connection of the workspace (the connection's grant stays behind its secret reference)")
            .Produces<Guid>(StatusCodes.Status201Created);

        workspaceGroup.MapWorkspaceGet("/integrations", ListAsync)
            .WithName("Integrations.Calendar.List")
            .WithSummary("The workspace's calendar bindings with their sync health and conflicts")
            .Produces<IReadOnlyList<CalendarIntegrationDto>>();

        workspaceGroup.MapWorkspaceGet("/items/{itemId:guid}/links", ListItemLinksAsync)
            .WithName("Integrations.Calendar.ListItemLinks")
            .WithSummary("How the workspace's calendar bindings hold one item: the link, a provider removal and a sync conflict")
            .Produces<IReadOnlyList<CalendarItemLinkDto>>();

        workspaceGroup.MapResourcePost("/items/{itemId:guid}/push", PushItemAsync)
            .WithIdempotencyKey()
            .WithName("Integrations.Calendar.PushItem")
            .WithSummary("Write the Notrelix title and due date of an item to the calendar of a Push or Both binding; this also settles a sync conflict")
            .Produces<CalendarItemLinkDto>();

        workspaceGroup.MapWorkspaceGet("/connections/{connectionId:guid}/calendars", ListProviderCalendarsAsync)
            .WithName("Integrations.Calendar.ListProviderCalendars")
            .WithSummary("The calendars of the provider account behind a connection, for the calendar picker")
            .Produces<IReadOnlyList<ProviderCalendarDto>>();

        var calendarGroup = app
            .MapGroup("/api/v1/calendar-integrations/{integrationId:guid}")
            .WithTags("Integrations.Calendar")
            .WithOpenApi();

        calendarGroup.MapResourcePost("/sync", TriggerSyncAsync)
            .WithIdempotencyKey()
            .WithName("Integrations.Calendar.TriggerSync")
            .WithSummary("Sync now: queue one sync run on the binding; a press while one runs answers that run")
            .Produces<CalendarSyncRunDto>(StatusCodes.Status202Accepted);

        calendarGroup.MapResourceDelete("/", DisconnectAsync)
            .WithIdempotencyKey()
            .WithName("Integrations.Calendar.Disconnect")
            .WithSummary("Disconnect a calendar integration")
            .Produces(StatusCodes.Status204NoContent);

        var webhookGroup = app
            .MapGroup("/api/v1/integrations/calendar/webhooks/{provider}/{webhookPath}")
            .WithTags("Integrations.Calendar")
            .WithOpenApi();

        webhookGroup.MapPublicPost("/", WebhookAsync)
            .WithName("Integrations.Calendar.HandleWebhook")
            .WithSummary("Verified provider webhook callback intake")
            .AllowAnonymous()
            .WithMetadata(new SignatureAuthenticatedWebhookAttribute())
            .WithMetadata(new RateLimitPolicyAttribute("WebhookIntakeByIp"));

        return app;
    }

    private static async Task<IResult> WebhookAsync(
        string provider, string webhookPath, HttpRequest request, ISender sender, CancellationToken cancellationToken)
    {
        // Raw HTTP boundary (TAC-AI-FLOW-07): content-type allowlist + bounded
        // raw-byte body read happen BEFORE anything is materialized or trusted.
        // The provider contract is application/json; any other media type is
        // rejected at the boundary with 415. The body is read as exact raw
        // bytes (never re-serialized), bounded for known and unknown lengths.
        var contentType = MediaTypeHeaderValue.TryParse(request.ContentType, out var parsed)
            ? parsed.MediaType
            : null;
        if (!string.Equals(contentType, WebhookBoundedBodyReader.WebhookContentType, StringComparison.OrdinalIgnoreCase))
        {
            return BoundaryProblem(
                ErrorCodes.WebhookUnsupportedMediaType,
                "Unsupported Media Type",
                $"Provider webhook callbacks require Content-Type {WebhookBoundedBodyReader.WebhookContentType}.",
                StatusCodes.Status415UnsupportedMediaType,
                request);
        }

        byte[]? rawBytes;
        try
        {
            rawBytes = await WebhookBoundedBodyReader.ReadAsync(request, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            // The bounded-read timeout is a boundary failure: a provider that
            // drips the body slower than the webhook read deadline is rejected
            // with a stable client/protocol error instead of a 500.
            return BoundaryProblem(
                ErrorCodes.WebhookPayloadTooLarge,
                "Request Timeout",
                "Provider webhook callback body was not fully received within the read deadline.",
                StatusCodes.Status408RequestTimeout,
                request);
        }
        if (rawBytes is null)
        {
            return BoundaryProblem(
                ErrorCodes.WebhookPayloadTooLarge,
                "Payload Too Large",
                $"Provider webhook callback body must not exceed {WebhookBoundedBodyReader.MaxWebhookPayloadBytes} bytes.",
                StatusCodes.Status413PayloadTooLarge,
                request);
        }

        if (rawBytes.Length == 0)
        {
            return BoundaryProblem(
                ErrorCodes.WebhookEmptyBody,
                "Bad Request",
                "Provider webhook callback body must not be empty.",
                StatusCodes.Status400BadRequest,
                request);
        }

        // Exact raw bytes are preserved for signature and hash semantics: the
        // string is a strict UTF-8 decode of the same bytes the provider signed.
        string rawBody;
        try
        {
            rawBody = new UTF8Encoding(false, true).GetString(rawBytes);
        }
        catch (DecoderFallbackException)
        {
            return BoundaryProblem(
                ErrorCodes.WebhookMalformedBody,
                "Bad Request",
                "Provider webhook callback body is not valid UTF-8.",
                StatusCodes.Status400BadRequest,
                request);
        }

        try
        {
            using var _ = JsonDocument.Parse(rawBody);
        }
        catch (JsonException)
        {
            return BoundaryProblem(
                ErrorCodes.WebhookMalformedBody,
                "Bad Request",
                "Provider webhook callback body is not valid JSON.",
                StatusCodes.Status400BadRequest,
                request);
        }

        var signature = request.Headers["X-Calendar-Signature"].FirstOrDefault() ?? string.Empty;
        var timestamp = request.Headers["X-Calendar-Timestamp"].FirstOrDefault() ?? string.Empty;

        // The callback travels the canonical request pipeline (validation,
        // descriptors, contracts) — not a direct handler invocation. The
        // route now carries the per-connection webhook path; the legacy
        // provider-only route no longer exists and fails closed (404).
        var result = await sender.Send(
            new HandleCalendarWebhookCommand(provider, signature, timestamp, rawBody, webhookPath),
            cancellationToken);

        return result.Succeeded ? Results.Ok() : Results.Unauthorized();
    }

    private static async Task<IResult> ConnectAsync(Guid workspaceId, ConnectCalendarRequest body, ISender sender)
    {
        var result = await sender.Send(new ConnectCalendarCommand(
            workspaceId, body.ConnectionId, body.CalendarId, body.SyncDirection));
        return result.ToCreatedResult();
    }

    private static async Task<IResult> ListAsync(Guid workspaceId, ISender sender)
        => (await sender.Send(new ListCalendarIntegrationsQuery(workspaceId))).ToApiResult();

    private static async Task<IResult> ListItemLinksAsync(Guid workspaceId, Guid itemId, ISender sender)
        => (await sender.Send(new ListItemCalendarLinksQuery(workspaceId, itemId))).ToApiResult();

    private static async Task<IResult> PushItemAsync(Guid workspaceId, Guid itemId, PushItemToCalendarRequest body, ISender sender)
        => (await sender.Send(new PushItemToCalendarCommand(workspaceId, itemId, body.IntegrationId))).ToApiResult();

    private static async Task<IResult> ListProviderCalendarsAsync(Guid workspaceId, Guid connectionId, ISender sender)
        => (await sender.Send(new ListProviderCalendarsQuery(workspaceId, connectionId))).ToApiResult();

    private static async Task<IResult> TriggerSyncAsync(Guid integrationId, ISender sender)
    {
        var result = await sender.Send(new TriggerCalendarSyncCommand(integrationId));
        return result.Succeeded ? Results.Json(result.Data, statusCode: StatusCodes.Status202Accepted) : result.ToApiResult();
    }

    private static async Task<IResult> DisconnectAsync(Guid integrationId, ISender sender)
    {
        var result = await sender.Send(new DisconnectCalendarCommand(integrationId));
        return result.ToNoContentResult();
    }
}
