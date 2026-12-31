using System.Text;
using Notrelix.API.Extensions;
using Notrelix.API.Middleware;
using Notrelix.API.RateLimiting;
using Notrelix.Application.Features.Integrations.Repositories;
using Notrelix.Application.Features.Integrations.Repositories.Commands.LinkRepository;
using Notrelix.Application.Features.Integrations.Repositories.Commands.ReceiveRepositoryWebhook;
using Notrelix.Application.Features.Integrations.Repositories.Commands.SetRepositorySync;
using Notrelix.Application.Features.Integrations.Repositories.Commands.StartRepositoryImport;
using Notrelix.Application.Features.Integrations.Repositories.Commands.UnlinkRepository;
using Notrelix.Application.Features.Integrations.Repositories.Queries.ListRepositoryLinks;

namespace Notrelix.API.Endpoints.Integrations.Connections;

public static class RepositoryEndpoints
{
    public sealed record LinkRepositoryRequest(Guid ConnectionId, string Repository);
    public sealed record SetRepositorySyncRequest(Guid? BoardId);

    public static IEndpointRouteBuilder AddRepositoryEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/workspaces/{workspaceId:guid}/integrations/repositories")
            .WithTags("Integrations.Repositories")
            .WithOpenApi();

        group.MapWorkspaceGet("/", async (Guid workspaceId, ISender sender) =>
                (await sender.Send(new ListRepositoryLinksQuery(workspaceId))).ToApiResult())
            .WithName("Integrations.Repositories.List")
            .WithSummary("The GitHub repositories the workspace listens to, with the event types each delivers")
            .Produces<IReadOnlyList<RepositoryLinkDto>>();

        group.MapResourcePost("/", async (
                Guid workspaceId, LinkRepositoryRequest body, HttpRequest request, IConfiguration configuration, ISender sender) =>
            {
                var baseUrl = configuration["Integrations:PublicApiBaseUrl"] is { Length: > 0 } configured
                    ? configured
                    : $"{request.Scheme}://{request.Host}";
                return (await sender.Send(new LinkRepositoryCommand(workspaceId, body.ConnectionId, body.Repository, baseUrl)))
                    .ToApiResult();
            })
            .WithName("Integrations.Repositories.Link")
            .WithSummary("Listen to a repository of the connected GitHub account and register its webhook")
            .Produces<RepositoryLinkDto>();

        group.MapResourcePut("/{repositoryId:guid}/sync", async (
                Guid workspaceId, Guid repositoryId, SetRepositorySyncRequest body, ISender sender) =>
                (await sender.Send(new SetRepositorySyncCommand(workspaceId, repositoryId, body.BoardId))).ToApiResult())
            .WithName("Integrations.Repositories.SetSync")
            .WithSummary("Choose the board that mirrors the repository's issues, or turn issue sync off")
            .Produces<RepositoryLinkDto>();

        group.MapResourcePost("/{repositoryId:guid}/import", async (Guid workspaceId, Guid repositoryId, ISender sender) =>
                (await sender.Send(new StartRepositoryImportCommand(workspaceId, repositoryId))).ToApiResult())
            .WithName("Integrations.Repositories.Import")
            .WithSummary("Import the repository's issues into its board; an issue that already has an item is skipped")
            .Produces<RepositoryLinkDto>();

        group.MapResourceDelete("/{repositoryId:guid}", async (Guid workspaceId, Guid repositoryId, ISender sender) =>
                (await sender.Send(new UnlinkRepositoryCommand(workspaceId, repositoryId))).ToNoContentResult())
            .WithName("Integrations.Repositories.Unlink")
            .WithSummary("Stop listening to a repository")
            .Produces(StatusCodes.Status204NoContent);

        app.MapGroup("/api/v1/integrations/github/webhooks/{webhookPath}")
            .WithTags("Integrations.Repositories")
            .WithOpenApi()
            .MapPublicPost("/", WebhookAsync)
            .WithName("Integrations.Repositories.HandleWebhook")
            .WithSummary("Signed GitHub webhook intake")
            .AllowAnonymous()
            .WithMetadata(new SignatureAuthenticatedWebhookAttribute())
            .WithMetadata(new RateLimitPolicyAttribute("WebhookIntakeByIp"));

        return app;
    }

    private static async Task<IResult> WebhookAsync(
        string webhookPath, HttpRequest request, ISender sender, CancellationToken cancellationToken)
    {
        // Content type and size are checked before anything is read whole or trusted.
        if (!request.HasJsonContentType()) return Results.StatusCode(StatusCodes.Status415UnsupportedMediaType);
        byte[]? raw;
        try
        {
            raw = await WebhookBoundedBodyReader.ReadAsync(request, cancellationToken);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return Results.StatusCode(StatusCodes.Status408RequestTimeout);
        }

        if (raw is null) return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);

        string body;
        try
        {
            body = new UTF8Encoding(false, true).GetString(raw);
        }
        catch (DecoderFallbackException)
        {
            return Results.BadRequest();
        }

        var result = await sender.Send(
            new ReceiveRepositoryWebhookCommand(
                webhookPath,
                request.Headers["X-GitHub-Event"].FirstOrDefault() ?? string.Empty,
                request.Headers["X-Hub-Signature-256"].FirstOrDefault() ?? string.Empty,
                body),
            cancellationToken);
        return result.Succeeded ? Results.Accepted() : Results.Unauthorized();
    }
}
