namespace Notrelix.API.Contracts.Integrations.Calendar.Requests;

/// <summary>Writes the Notrelix title and due date of an item to the calendar of one binding.</summary>
public record PushItemToCalendarRequest(Guid IntegrationId);
