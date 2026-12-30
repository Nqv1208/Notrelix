using global::Notrelix.Application.Common.Models;
using DomainRule = Notrelix.Domain.Common.Exceptions.BusinessRuleException;
using Notrelix.Domain.Integrations;
using Notrelix.Domain.Integrations.Rules;
using Notrelix.Application.Features.Integrations.Abstractions;
using Notrelix.Application.Features.Integrations.Calendar.DTOs;
using Notrelix.Application.Features.Integrations.Connections;
using Notrelix.Application.Features.Integrations.Public.Secrets;

namespace Notrelix.Application.Features.Integrations.Calendar.Queries.ListProviderCalendars;

/// <summary>
/// The calendars of the provider account behind an Active connection (the calendar picker). The read goes through the provider
/// port with the connection's access token, which is read behind its secret reference and never returned. A connection of another
/// workspace, a revoked one and an unknown id are NotFound; a provider that cannot answer is a business-rule failure with a code.
/// </summary>
public sealed record ListProviderCalendarsQuery(Guid WorkspaceId, Guid ConnectionId)
    : IQuery<Result<IReadOnlyList<ProviderCalendarDto>>>, IReadRequest, IWorkspaceRequest, IAuthenticatedRequest, IRequirePermission
{
    public PermissionAction Action => PermissionAction.ManageIntegrations;
    public ResourceRef Resource => ResourceRef.Create(ResourceKind.Create("workspaces.workspace"), WorkspaceId);
}

public sealed class ListProviderCalendarsQueryHandler(
    IIntegrationDbContext context,
    IIntegrationSecretStore secrets,
    ICalendarProviderClient provider) : IRequestHandler<ListProviderCalendarsQuery, Result<IReadOnlyList<ProviderCalendarDto>>>
{
    public async Task<Result<IReadOnlyList<ProviderCalendarDto>>> Handle(
        ListProviderCalendarsQuery request, CancellationToken cancellationToken)
    {
        var connection = await IntegrationConnectionLookup.RequireAsync(context, request.WorkspaceId, request.ConnectionId, cancellationToken);
        if (connection.Provider is not (IntegrationProvider.Google or IntegrationProvider.Microsoft))
            throw new NotFoundException(nameof(IntegrationConnection), request.ConnectionId);
        CalendarSyncRules.EnsureConnectionActive(connection.Status == IntegrationConnectionStatus.Active);
        await IntegrationPermissions.RequireAsync(context, connection, IntegrationPermissions.ListCalendars, cancellationToken);

        var token = await IntegrationAccessTokens.ReadAsync(context, secrets, connection, cancellationToken);
        if (token is null)
            throw new DomainRule(IntegrationRuleCodes.Integrations_Calendar_ProviderRead, "The connection has no usable grant; reconnect it.");

        var read = await provider.ListCalendarsAsync(connection.Provider, token, cancellationToken);
        if (!read.Succeeded)
            throw new DomainRule(IntegrationRuleCodes.Integrations_Calendar_ProviderRead, "The provider could not list its calendars now.");

        return Result<IReadOnlyList<ProviderCalendarDto>>.Success(
            read.Value!.Select(c => new ProviderCalendarDto(c.Id, c.Name, c.Primary)).ToList());
    }
}
