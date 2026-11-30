using Notrelix.API.Extensions;
using Notrelix.Application.Features.Accounts.Audit.Queries.ListAccountAudit;

namespace Notrelix.API.Endpoints.Accounts;

public static class ListAccountAuditEndpoint
{
    public static IEndpointRouteBuilder MapListAccountAudit(this IEndpointRouteBuilder group)
    {
        group.MapAccountGet("/audit", HandleAsync)
            .WithName("Accounts.Audit.List")
            .WithTags("Accounts")
            .WithSummary("The account's administration changes, newest first")
            .WithDescription("Renames, MFA and single sign-on requirement switches, sign-in providers and organization domains. Filters: kind (repeatable), actorUserId, from, to. Pages of at most 50 (limit, default 20); before is the occurredAt of the previous page's last row.")
            .Produces<AccountAuditPageDto>();
        return group;
    }

    private static async Task<IResult> HandleAsync(
        string[]? kind,
        Guid? actorUserId,
        DateTimeOffset? from,
        DateTimeOffset? to,
        DateTimeOffset? before,
        int? limit,
        ISender sender,
        CancellationToken ct) =>
        (await sender.Send(new ListAccountAuditQuery(kind, actorUserId, from, to, before, limit ?? 20), ct)).ToApiResult();
}
