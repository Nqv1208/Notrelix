using Notrelix.API.Extensions;
using Notrelix.API.RateLimiting;
using Notrelix.Application.Features.Documents.Pages.Queries.GetPublicPage;

namespace Notrelix.API.Endpoints.Documents.Pages.Public;

/// <summary>
/// The anonymous face of a page that has a public link, addressed only by the link's unguessable token. One read
/// route and no write route. It is limited per address and per link before anything runs; a token that opens nothing
/// (wrong, revoked, expired, public links off, page in the trash) is a 404 that does not say which. Every answer is
/// marked not for search engines and not cacheable, so revoking a link takes effect on the next request.
/// </summary>
public static class MapPublicPageEndpoints
{
    public static IEndpointRouteBuilder MapPublicPages(this IEndpointRouteBuilder app)
    {
        var group = app
            .MapGroup("/api/v1/public/pages/{linkToken}")
            .WithTags("Documents.PublicPages")
            .WithOpenApi();

        group.MapPublicGet("/", GetAsync)
            .WithMetadata(new RateLimitPolicyAttribute("PublicPageReadByIpAndLink"))
            .WithMetadata(new RateLimitPolicyAttribute("PublicPageByLink"))
            .WithName("Documents.PublicPages.Get")
            .WithSummary("Read a page through its public link, without signing in");
        return app;
    }

    private static async Task<IResult> GetAsync(string linkToken, HttpContext http, ISender sender, CancellationToken cancellationToken)
    {
        // OnStarting, not a plain header write: an error answer is rebuilt by the exception handler, which clears headers.
        http.Response.OnStarting(static state =>
        {
            var headers = ((HttpContext)state).Response.Headers;
            headers["X-Robots-Tag"] = "noindex, nofollow";
            headers["Cache-Control"] = "no-store";
            return Task.CompletedTask;
        }, http);

        var result = await sender.Send(new GetPublicPageQuery(linkToken), cancellationToken);
        return result.ToApiResult();
    }
}
