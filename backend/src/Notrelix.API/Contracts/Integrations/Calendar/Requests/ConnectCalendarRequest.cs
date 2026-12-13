namespace Notrelix.API.Contracts.Integrations.Calendar.Requests;

/// <summary>Binds a provider calendar to an Active connection. The connection holds the grant; the request carries no token.</summary>
public record ConnectCalendarRequest(Guid ConnectionId, string CalendarId, string SyncDirection);
