using System.Buffers.Binary;
using Notrelix.API.Collab;
using Notrelix.API.Extensions;
using Notrelix.Application.Features.Documents.Collab.Commands.AppendCollabUpdate;
using Notrelix.Application.Features.Documents.Collab.Commands.EnableLiveEditing;
using Notrelix.Application.Features.Documents.Collab.Commands.IssueCollabTicket;
using Notrelix.Application.Features.Documents.Collab.Commands.ProjectCollabDocument;
using Notrelix.Application.Features.Documents.Collab.Services;
using Notrelix.Application.Features.Documents.Collab.Commands.StoreCollabSnapshot;
using Notrelix.Application.Features.Documents.Collab.Queries.GetCollabSnapshot;
using Notrelix.Application.Features.Documents.Collab.Queries.GetCollabState;
using Notrelix.Application.Features.Documents.Collab.Queries.GetCollabUpdates;

namespace Notrelix.API.Endpoints.Documents.Collab;

public static class MapCollabEndpoints
{
    private const string OctetStream = "application/octet-stream";
    private const string ActorsHeader = "X-Collab-Actors";
    private const string LastSeqHeader = "X-Collab-Last-Seq";

    public static IEndpointRouteBuilder AddCollabEndpoints(this IEndpointRouteBuilder app)
    {
        // The two calls a signed-in person makes. Everything else belongs to the collab server.
        var pageGroup = app
            .MapGroup("/api/v1/pages/{pageId:guid}")
            .WithTags("Documents.Collab")
            .WithOpenApi();

        pageGroup.MapResourcePost("/collab/enable", EnableAsync)
            .WithName("Documents.Collab.EnableLiveEditing")
            .WithSummary("Hand a page to live co-editing")
            .Produces<LiveEditingDto>(StatusCodes.Status200OK, "application/json")
            .ProducesProblems(StatusCodes.Status404NotFound);
        pageGroup.MapResourcePost("/collab-ticket", IssueTicketAsync)
            .WithName("Documents.Collab.IssueTicket")
            .WithSummary("Get a short-lived ticket to open the live editing socket of a page")
            .Produces<CollabTicketDto>(StatusCodes.Status200OK, "application/json")
            .ProducesProblems(StatusCodes.Status404NotFound);

        // Server to server, behind the collab service credential; never in the public contract and denied at the edge.
        var internalGroup = app.MapGroup("/internal/collab");
        internalGroup.MapInternalPost("/authorize", AuthorizeAsync).ExcludeFromDescription();
        internalGroup.MapInternalPost("/recheck", RecheckAsync).ExcludeFromDescription();
        internalGroup.MapInternalGet("/pages/{pageId:guid}/state", StateAsync).ExcludeFromDescription();
        internalGroup.MapInternalGet("/pages/{pageId:guid}/snapshot", SnapshotAsync).ExcludeFromDescription();
        internalGroup.MapInternalPost("/pages/{pageId:guid}/snapshot", StoreSnapshotAsync).ExcludeFromDescription();
        internalGroup.MapInternalGet("/pages/{pageId:guid}/updates", UpdatesAsync).ExcludeFromDescription();
        internalGroup.MapInternalPost("/pages/{pageId:guid}/updates", AppendAsync).ExcludeFromDescription();
        internalGroup.MapInternalPost("/pages/{pageId:guid}/projection", ProjectAsync).ExcludeFromDescription();
        return app;
    }

    public sealed record ProjectionRequest(List<CollabBlock>? Blocks);

    private static async Task<IResult> ProjectAsync(Guid pageId, int epoch, long seq, ProjectionRequest body, ISender sender) =>
        body.Blocks is null
            ? EndpointExtensions.InvalidInput("A projection carries the blocks of the page.")
            : (await sender.Send(new ProjectCollabDocumentCommand(pageId, epoch, seq, body.Blocks))).ToNoContentResult();

    private static async Task<IResult> EnableAsync(Guid pageId, ISender sender) =>
        (await sender.Send(new EnableLiveEditingCommand(pageId))).ToApiResult();

    private static async Task<IResult> IssueTicketAsync(Guid pageId, ISender sender) =>
        (await sender.Send(new IssueCollabTicketCommand(pageId))).ToApiResult();

    public sealed record AuthorizeRequest(string? Ticket);

    public sealed record RecheckRequest(Guid PageId, List<Guid>? UserIds);

    private static async Task<IResult> AuthorizeAsync(AuthorizeRequest body, ICollabSessionAuthorizer authorizer, CancellationToken ct)
    {
        var response = string.IsNullOrWhiteSpace(body.Ticket) ? null : await authorizer.AuthorizeAsync(body.Ticket, ct);
        // One refusal for every reason, so the answer never says whether a page, person or ticket exists.
        return response is null ? Results.Problem(statusCode: StatusCodes.Status404NotFound, title: "Not found") : Results.Ok(response);
    }

    private static async Task<IResult> RecheckAsync(RecheckRequest body, ICollabSessionAuthorizer authorizer, CancellationToken ct)
    {
        if (body.PageId == Guid.Empty || body.UserIds is not { Count: > 0 and <= CollabSessionAuthorizer.MaxRecheckUsers })
            return EndpointExtensions.InvalidInput("A recheck names one page and between 1 and 200 people.");
        return Results.Ok(await authorizer.RecheckAsync(body.PageId, body.UserIds, ct));
    }

    private static async Task<IResult> StateAsync(Guid pageId, ISender sender) =>
        (await sender.Send(new GetCollabStateQuery(pageId))).ToApiResult();

    private static async Task<IResult> SnapshotAsync(Guid pageId, int epoch, ISender sender)
    {
        var result = await sender.Send(new GetCollabSnapshotQuery(pageId, epoch));
        return result.Succeeded ? Results.File(result.Data!, OctetStream) : result.ToApiResult();
    }

    private static async Task<IResult> UpdatesAsync(Guid pageId, int epoch, long afterSeq, HttpContext http, ISender sender)
    {
        var result = await sender.Send(new GetCollabUpdatesQuery(pageId, epoch, afterSeq));
        if (!result.Succeeded) return result.ToApiResult();

        // Frames: [uint32 big-endian length][update bytes], in sequence order.
        var frames = new byte[result.Data!.Updates.Sum(u => 4 + u.Length)];
        var offset = 0;
        foreach (var update in result.Data.Updates)
        {
            BinaryPrimitives.WriteUInt32BigEndian(frames.AsSpan(offset, 4), (uint)update.Length);
            update.CopyTo(frames, offset + 4);
            offset += 4 + update.Length;
        }

        http.Response.Headers[LastSeqHeader] = result.Data.LastSeq.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return Results.File(frames, OctetStream);
    }

    private static async Task<IResult> AppendAsync(Guid pageId, int epoch, HttpRequest request, ISender sender, CancellationToken ct)
    {
        if (!TryReadActors(request, out var actors)) return EndpointExtensions.InvalidInput($"{ActorsHeader} names between 1 and 64 people.");
        var body = await CollabRequestBody.ReadAsync(request, ct);
        if (body is null) return Results.Problem(statusCode: StatusCodes.Status413PayloadTooLarge, title: "Payload too large");

        var result = await sender.Send(new AppendCollabUpdateCommand(pageId, epoch, body, actors));
        return TooLarge(result) ? Results.Problem(statusCode: StatusCodes.Status413PayloadTooLarge, title: "Payload too large") : result.ToApiResult();
    }

    private static async Task<IResult> StoreSnapshotAsync(Guid pageId, int epoch, long upToSeq, HttpRequest request, ISender sender, CancellationToken ct)
    {
        var body = await CollabRequestBody.ReadAsync(request, ct);
        if (body is null) return Results.Problem(statusCode: StatusCodes.Status413PayloadTooLarge, title: "Payload too large");

        var result = await sender.Send(new StoreCollabSnapshotCommand(pageId, epoch, upToSeq, body));
        return TooLarge(result) ? Results.Problem(statusCode: StatusCodes.Status413PayloadTooLarge, title: "Payload too large") : result.ToNoContentResult();
    }

    /// <summary>The shared document would pass the 8 MiB the server stores for one page: the collab server closes the page.</summary>
    private static bool TooLarge(Notrelix.Application.Common.Models.Result result) =>
        result.TypedErrors.Any(e => e.Code == Notrelix.Application.Features.Documents.Collab.Services.CollabErrors.TooLarge.Code);

    private static bool TryReadActors(HttpRequest request, out List<Guid> actors)
    {
        actors = [];
        foreach (var part in request.Headers[ActorsHeader].ToString().Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            if (!Guid.TryParse(part, out var id) || id == Guid.Empty) return false;
            actors.Add(id);
        }

        actors = actors.Distinct().ToList();
        return actors.Count is > 0 and <= AppendCollabUpdateCommand.MaxActors;
    }
}
