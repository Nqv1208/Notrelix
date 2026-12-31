using DomainRule = Notrelix.Domain.Common.Exceptions.BusinessRuleException;
using Notrelix.Application.Features.Integrations.Abstractions;
using Notrelix.Domain.Integrations;

namespace Notrelix.Application.Features.Integrations.Connections;

/// <summary>
/// What each feature of a provider needs from the grant (UC-INT-C05). A connection can lack a permission because the member
/// did not approve it, or because the feature came after the connection. The feature then stays off and the connection page
/// asks for it: authorizing the provider again always asks for every permission of the provider.
/// </summary>
public static class IntegrationPermissions
{
    public const string ListCalendars = "list-calendars";
    public const string ReadEvents = "read-events";
    public const string SendMessages = "send-messages";
    public const string WriteIssues = "write-issues";

    private const string Google = "https://www.googleapis.com/auth/";

    /// <summary>Any one of the scopes is enough; the narrowest, which Notrelix asks for, comes first.</summary>
    private static readonly IReadOnlyList<(IntegrationProvider Provider, string Permission, string[] Scopes)> Needs =
    [
        (IntegrationProvider.Google, ListCalendars,
            [Google + "calendar.calendarlist.readonly", Google + "calendar.calendarlist", Google + "calendar.readonly", Google + "calendar"]),
        (IntegrationProvider.Google, ReadEvents,
            [Google + "calendar.events", Google + "calendar.events.readonly", Google + "calendar.readonly", Google + "calendar"]),
        (IntegrationProvider.Slack, SendMessages, ["chat:write"]),
        (IntegrationProvider.Github, WriteIssues, ["repo"]),
    ];

    /// <summary>The permissions of the provider that none of the granted scopes gives.</summary>
    public static IReadOnlyList<string> Missing(IntegrationProvider provider, IReadOnlyCollection<string> scopes) => Needs
        .Where(need => need.Provider == provider && !need.Scopes.Any(scopes.Contains))
        .Select(need => need.Permission)
        .ToList();

    /// <summary>Whether the connection, read with its scopes, carries the permission.</summary>
    public static bool Granted(IntegrationConnection connection, string permission) =>
        !Missing(connection.Provider, connection.Scopes.Select(s => s.Scope).ToList()).Contains(permission);

    /// <summary>Refuses a feature whose permission the connection lacks, before the provider is called.</summary>
    public static async Task RequireAsync(
        IIntegrationDbContext context, IntegrationConnection connection, string permission, CancellationToken cancellationToken)
    {
        var scopes = await context.IntegrationScopes.AsNoTracking()
            .Where(s => s.ConnectionId == connection.Id)
            .Select(s => s.Scope)
            .ToListAsync(cancellationToken);
        if (Missing(connection.Provider, scopes).Contains(permission))
            throw new DomainRule(
                IntegrationRuleCodes.Integrations_Connection_PermissionMissing,
                "The connection does not have this permission yet; authorize it again to approve it.");
    }
}
