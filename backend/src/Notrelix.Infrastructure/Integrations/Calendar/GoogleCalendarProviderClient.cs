using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.RegularExpressions;
using Notrelix.Application.Features.Integrations.Abstractions;
using Notrelix.Application.Features.Integrations.Connections;
using Notrelix.Domain.Integrations.Connections;

namespace Notrelix.Infrastructure.Integrations.Calendar;

/// <summary>
/// The Google Calendar adapter of <see cref="ICalendarProviderClient"/> (v3 REST). It makes two read calls and one write call, to fixed Google
/// addresses (the calendar list, one calendar's events, and one event of it); the calendar and event ids are escaped as path segments and never form an address.
///
/// <list type="bullet">
///   <item>Every answer is translated to a <see cref="ProviderOutcome"/>; the response body, the status text and the token are never
///   logged or returned. A 410 on a change token is reported as an expired cursor, not a failure.</item>
///   <item>Provider content is untrusted (UC-INT-H08 direction): a title is cut to plain text (tags stripped, control characters
///   dropped, length limited) before it leaves the adapter.</item>
///   <item>Only an event created for a Notrelix item (its private properties name the item) maps to an item; the adapter reads those
///   properties and nothing else of the extended data.</item>
///   <item>Microsoft is not served yet: it answers Terminal, so a binding on it fails with a code instead of calling a provider
///   with the wrong protocol.</item>
/// </list>
/// </summary>
internal sealed class GoogleCalendarProviderClient(HttpClient http, ILogger<GoogleCalendarProviderClient> logger) : ICalendarProviderClient
{
    internal const string Base = "https://www.googleapis.com/calendar/v3/";
    internal const string ItemKindProperty = "notrelixItemKind";
    internal const string ItemIdProperty = "notrelixItemId";
    internal const int MaxTitleLength = 500;
    private const int PageSize = 250;

    private static readonly Regex Tags = new("<[^>]*>", RegexOptions.Compiled | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));

    public async Task<ProviderCalendarResult<IReadOnlyList<ProviderCalendar>>> ListCalendarsAsync(
        IntegrationProvider provider, string accessToken, CancellationToken cancellationToken)
    {
        if (provider != IntegrationProvider.Google) return new(ProviderOutcome.Terminal);

        var (outcome, document, retryAfter) = await GetAsync($"{Base}users/me/calendarList?minAccessRole=reader&maxResults=250", accessToken, cancellationToken);
        if (outcome != ProviderOutcome.Success || document is null) return new(outcome, RetryAfter: retryAfter);

        using (document)
        {
            var list = new List<ProviderCalendar>();
            if (document.RootElement.TryGetProperty("items", out var items) && items.ValueKind == JsonValueKind.Array)
            {
                foreach (var entry in items.EnumerateArray())
                {
                    var id = Text(entry, "id");
                    if (string.IsNullOrEmpty(id)) continue;
                    var name = Plain(Text(entry, "summaryOverride") ?? Text(entry, "summary")) ?? id;
                    list.Add(new ProviderCalendar(id, name, entry.TryGetProperty("primary", out var primary) && primary.ValueKind == JsonValueKind.True));
                }
            }

            return new(ProviderOutcome.Success, list);
        }
    }

    public async Task<ProviderCalendarResult<ProviderEventPage>> ListEventsAsync(
        IntegrationProvider provider, string accessToken, string calendarId, ProviderEventCursor? cursor, CancellationToken cancellationToken)
    {
        if (provider != IntegrationProvider.Google) return new(ProviderOutcome.Terminal);

        var query = new List<string> { $"maxResults={PageSize}", "showDeleted=true", "singleEvents=true" };
        if (cursor?.SyncToken is { } sync) query.Add("syncToken=" + Uri.EscapeDataString(sync));
        if (cursor?.PageToken is { } page) query.Add("pageToken=" + Uri.EscapeDataString(page));
        var url = $"{Base}calendars/{Uri.EscapeDataString(calendarId)}/events?{string.Join('&', query)}";

        var (outcome, document, retryAfter, gone) = await GetWithGoneAsync(url, accessToken, cancellationToken);
        if (gone && cursor?.SyncToken is not null) return new(ProviderOutcome.Terminal, CursorExpired: true);
        if (outcome != ProviderOutcome.Success || document is null) return new(outcome, RetryAfter: retryAfter);

        using (document)
        {
            var root = document.RootElement;
            var events = new List<ProviderCalendarEvent>();
            if (root.TryGetProperty("items", out var items) && items.ValueKind == JsonValueKind.Array)
            {
                foreach (var entry in items.EnumerateArray())
                {
                    var id = Text(entry, "id");
                    if (string.IsNullOrEmpty(id) || id.Length > 512) continue;

                    string? kind = null;
                    Guid? itemId = null;
                    if (entry.TryGetProperty("extendedProperties", out var ext)
                        && ext.TryGetProperty("private", out var priv) && priv.ValueKind == JsonValueKind.Object)
                    {
                        kind = Text(priv, ItemKindProperty);
                        itemId = Guid.TryParse(Text(priv, ItemIdProperty), out var parsed) ? parsed : null;
                    }

                    events.Add(new ProviderCalendarEvent(
                        id,
                        Text(entry, "etag"),
                        string.Equals(Text(entry, "status"), "cancelled", StringComparison.Ordinal),
                        Plain(Text(entry, "summary")),
                        DueOf(entry),
                        kind,
                        itemId));
                }
            }

            return new(ProviderOutcome.Success, new ProviderEventPage(events, Text(root, "nextPageToken"), Text(root, "nextSyncToken")));
        }
    }

    public async Task<ProviderCalendarResult<ProviderEventWritten>> PutEventAsync(
        IntegrationProvider provider, string accessToken, string calendarId, ProviderEventUpsert upsert, CancellationToken cancellationToken)
    {
        if (provider != IntegrationProvider.Google) return new(ProviderOutcome.Terminal);

        // An all-day event on the due date; the item's identity travels in the event's private properties, which is how a later read finds it.
        var title = Plain(upsert.Title) ?? "-";
        var day = upsert.DueDate.Date;
        var body = JsonSerializer.Serialize(new
        {
            summary = title,
            // An event deleted at the provider and not yet read back is kept there as cancelled; a change must bring it back.
            status = "confirmed",
            start = AllDay(day, upsert.ExternalEventId is not null),
            end = AllDay(day.AddDays(1), upsert.ExternalEventId is not null),
            extendedProperties = new
            {
                @private = new Dictionary<string, string>
                {
                    [ItemKindProperty] = upsert.ItemKind,
                    [ItemIdProperty] = upsert.ItemId.ToString("D"),
                },
            },
        });
        var events = $"{Base}calendars/{Uri.EscapeDataString(calendarId)}/events";
        var (outcome, document, retryAfter, _) = upsert.ExternalEventId is { } existing
            ? await SendAsync(HttpMethod.Patch, $"{events}/{Uri.EscapeDataString(existing)}", accessToken, body, cancellationToken)
            : await SendAsync(HttpMethod.Post, events, accessToken, body, cancellationToken);
        if (outcome != ProviderOutcome.Success || document is null) return new(outcome, RetryAfter: retryAfter);

        using (document)
        {
            var id = Text(document.RootElement, "id");
            return string.IsNullOrEmpty(id) || id.Length > 512
                ? new(ProviderOutcome.Terminal)
                : new(ProviderOutcome.Success, new ProviderEventWritten(id, Text(document.RootElement, "etag"), Plain(Text(document.RootElement, "summary")), DueOf(document.RootElement)));
        }
    }

    /// <summary>
    /// An all-day start or end. A change merges into the stored object, so the time of an event that was made timed at the
    /// provider is cleared with nulls; an event may not hold both a date and a dateTime.
    /// </summary>
    private static Dictionary<string, string?> AllDay(DateTime day, bool change)
    {
        var value = new Dictionary<string, string?> { ["date"] = day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) };
        if (change) value["dateTime"] = value["timeZone"] = null;
        return value;
    }

    /// <summary>The date the event starts: an all-day `date` or the `dateTime` of a timed event, as UTC.</summary>
    private static DateTime? DueOf(JsonElement entry)
    {
        if (!entry.TryGetProperty("start", out var start) || start.ValueKind != JsonValueKind.Object) return null;
        var value = Text(start, "dateTime") ?? Text(start, "date");
        return value is not null
            && DateTime.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var parsed)
            ? parsed
            : null;
    }

    /// <summary>Plain text only: tags stripped, control characters dropped, length limited. Null when nothing is left.</summary>
    internal static string? Plain(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        string stripped;
        try
        {
            stripped = Tags.Replace(text, string.Empty);
        }
        catch (RegexMatchTimeoutException)
        {
            return null;
        }

        var clean = new string(stripped.Where(c => !char.IsControl(c) || c == ' ').ToArray()).Trim();
        if (clean.Length == 0) return null;
        return clean.Length > MaxTitleLength ? clean[..MaxTitleLength] : clean;
    }

    private static string? Text(JsonElement element, string name)
        => element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private async Task<(ProviderOutcome Outcome, JsonDocument? Document, TimeSpan? RetryAfter)> GetAsync(
        string url, string accessToken, CancellationToken cancellationToken)
    {
        var (outcome, document, retryAfter, _) = await GetWithGoneAsync(url, accessToken, cancellationToken);
        return (outcome, document, retryAfter);
    }

    private Task<(ProviderOutcome Outcome, JsonDocument? Document, TimeSpan? RetryAfter, bool Gone)> GetWithGoneAsync(
        string url, string accessToken, CancellationToken cancellationToken)
        => SendAsync(HttpMethod.Get, url, accessToken, null, cancellationToken);

    private async Task<(ProviderOutcome Outcome, JsonDocument? Document, TimeSpan? RetryAfter, bool Gone)> SendAsync(
        HttpMethod method, string url, string accessToken, string? json, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(method, url);
        if (json is not null) request.Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        try
        {
            using var response = await http.SendAsync(request, cancellationToken);
            var status = (int)response.StatusCode;
            if (status == (int)HttpStatusCode.Gone) return (ProviderOutcome.Terminal, null, null, true);

            // Google reports a quota as 403 with a rate reason as well as 429; a 403 that is not a quota is a refused grant.
            var outcome = ProviderOutcomes.FromHttpStatus(status);
            if (!response.IsSuccessStatusCode)
            {
                var wait = response.Headers.RetryAfter?.Delta ?? (response.Headers.RetryAfter?.Date is { } at ? at - DateTimeOffset.UtcNow : null);
                logger.LogInformation("Google Calendar answered {Status}", status);
                return (outcome, null, wait, false);
            }

            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            return (ProviderOutcome.Success, JsonDocument.Parse(body), null, false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return (ProviderOutcome.Retryable, null, null, false);
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException)
        {
            return (ProviderOutcome.Retryable, null, null, false);
        }
    }
}
