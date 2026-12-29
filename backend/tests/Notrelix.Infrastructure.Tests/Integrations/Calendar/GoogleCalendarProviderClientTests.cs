using System.Net;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using Notrelix.Application.Features.Integrations.Abstractions;
using Notrelix.Application.Features.Integrations.Connections;
using Notrelix.Domain.Integrations.Connections;
using Notrelix.Infrastructure.Integrations.Calendar;

namespace Notrelix.Infrastructure.Tests.Integrations.Calendar;

/// <summary>
/// The Google Calendar adapter against recorded-shape responses (no real Google call): paging and change tokens, the item identity in
/// private properties, removals, provider text kept to plain text, and every failure answered as a closed outcome that never carries
/// the provider's text or the token.
/// </summary>
public class GoogleCalendarProviderClientTests
{
    private const string Token = "ya29.secret-access-token";
    private static readonly Guid ItemId = Guid.Parse("11111111-1111-1111-1111-111111111111");

    private static (GoogleCalendarProviderClient Client, List<HttpRequestMessage> Requests) ClientAnswering(
        HttpStatusCode status, string body = "{}", Action<HttpResponseMessage>? decorate = null, Action<HttpRequestMessage>? capture = null)
    {
        var requests = new List<HttpRequestMessage>();
        var handler = new StubHandler(request =>
        {
            requests.Add(request);
            capture?.Invoke(request);
            var response = new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
            decorate?.Invoke(response);
            return response;
        });
        return (new GoogleCalendarProviderClient(new HttpClient(handler), NullLogger<GoogleCalendarProviderClient>.Instance), requests);
    }

    private static readonly string EventsBody = $$"""
        {
          "nextPageToken": "page-2",
          "items": [
            { "id": "e1", "etag": "\"1\"", "status": "confirmed", "summary": "<b>Close <script>alert(1)</script>books</b>",
              "start": { "date": "2026-11-20" },
              "extendedProperties": { "private": { "notrelixItemKind": "work-management.board-item", "notrelixItemId": "{{ItemId}}", "other": "x" } },
              "attendees": [ { "email": "someone@example.com" } ] },
            { "id": "e2", "status": "cancelled" },
            { "id": "e3", "summary": "Not ours", "start": { "dateTime": "2026-11-21T09:00:00+07:00" } }
          ]
        }
        """;

    [Fact]
    public async Task ListEvents_MapsTheItemIdentityRemovalsAndPlainTitles()
    {
        var (client, requests) = ClientAnswering(HttpStatusCode.OK, EventsBody);

        var result = await client.ListEventsAsync(IntegrationProvider.Google, Token, "team@example.com", null, default);

        result.Outcome.Should().Be(ProviderOutcome.Success);
        var page = result.Value!;
        page.NextPageToken.Should().Be("page-2");
        page.Events.Should().HaveCount(3);

        var mapped = page.Events[0];
        mapped.ExternalEventId.Should().Be("e1");
        mapped.ItemKind.Should().Be("work-management.board-item");
        mapped.ItemId.Should().Be(ItemId);
        mapped.Title.Should().Be("Close alert(1)books", "tags are stripped and the title is plain text");
        mapped.DueDate.Should().Be(new DateTime(2026, 11, 20, 0, 0, 0, DateTimeKind.Utc));

        page.Events[1].Deleted.Should().BeTrue();
        page.Events[2].ItemId.Should().BeNull("an event Notrelix did not create names no item");

        requests.Single().RequestUri!.AbsoluteUri.Should().StartWith("https://www.googleapis.com/calendar/v3/calendars/team%40example.com/events?");
        requests.Single().Headers.Authorization!.Parameter.Should().Be(Token);
    }

    [Fact]
    public async Task ListEvents_SendsTheCursor_AndReportsAnExpiredChangeToken()
    {
        var (client, requests) = ClientAnswering(HttpStatusCode.Gone);

        var result = await client.ListEventsAsync(
            IntegrationProvider.Google, Token, "primary", new ProviderEventCursor("p 1", "s/1"), default);

        result.CursorExpired.Should().BeTrue();
        var query = requests.Single().RequestUri!.Query;
        query.Should().Contain("syncToken=s%2F1").And.Contain("pageToken=p%201");
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, ProviderOutcome.AuthorizationFailed)]
    [InlineData(HttpStatusCode.TooManyRequests, ProviderOutcome.RateLimited)]
    [InlineData(HttpStatusCode.ServiceUnavailable, ProviderOutcome.Retryable)]
    [InlineData(HttpStatusCode.NotFound, ProviderOutcome.Terminal)]
    public async Task ListEvents_TranslatesAStatusToAClosedOutcome_WithoutProviderText(HttpStatusCode status, ProviderOutcome expected)
    {
        var (client, _) = ClientAnswering(status, "{\"error\":\"provider says: " + Token + "\"}", r => r.Headers.RetryAfter = new(TimeSpan.FromSeconds(30)));

        var result = await client.ListEventsAsync(IntegrationProvider.Google, Token, "primary", null, default);

        result.Outcome.Should().Be(expected);
        result.Value.Should().BeNull();
        if (expected == ProviderOutcome.RateLimited) result.RetryAfter.Should().Be(TimeSpan.FromSeconds(30));
    }

    [Fact]
    public async Task ListCalendars_ReturnsPlainNames_AndMarksThePrimary()
    {
        var (client, requests) = ClientAnswering(HttpStatusCode.OK,
            """{"items":[{"id":"a@x.com","summary":"A <i>cal</i>","primary":true},{"id":"b@x.com","summary":"B"},{"summary":"no id"}]}""");

        var result = await client.ListCalendarsAsync(IntegrationProvider.Google, Token, default);

        result.Value.Should().BeEquivalentTo(new[] { new ProviderCalendar("a@x.com", "A cal", true), new ProviderCalendar("b@x.com", "B", false) });
        requests.Single().RequestUri!.AbsoluteUri.Should().StartWith("https://www.googleapis.com/calendar/v3/users/me/calendarList");
    }

    [Fact]
    public async Task AProviderWithoutAnAdapter_AnswersTerminal_AndCallsNothing()
    {
        var (client, requests) = ClientAnswering(HttpStatusCode.OK);

        (await client.ListCalendarsAsync(IntegrationProvider.Microsoft, Token, default)).Outcome.Should().Be(ProviderOutcome.Terminal);
        (await client.ListEventsAsync(IntegrationProvider.Microsoft, Token, "c", null, default)).Outcome.Should().Be(ProviderOutcome.Terminal);
        requests.Should().BeEmpty();
    }

    [Fact]
    public async Task ATimeoutAndATransportFailure_AreRetryable()
    {
        var timeout = new GoogleCalendarProviderClient(
            new HttpClient(new StubHandler(_ => throw new TaskCanceledException())), NullLogger<GoogleCalendarProviderClient>.Instance);
        var broken = new GoogleCalendarProviderClient(
            new HttpClient(new StubHandler(_ => throw new HttpRequestException("boom"))), NullLogger<GoogleCalendarProviderClient>.Instance);

        (await timeout.ListEventsAsync(IntegrationProvider.Google, Token, "p", null, default)).Outcome.Should().Be(ProviderOutcome.Retryable);
        (await broken.ListEventsAsync(IntegrationProvider.Google, Token, "p", null, default)).Outcome.Should().Be(ProviderOutcome.Retryable);
    }

    [Fact]
    public async Task PutEvent_MakesAnAllDayEventWithTheItemIdentity_AndAnExistingOneIsPatched()
    {
        var bodies = new List<string>();
        var (client, requests) = ClientAnswering(
            HttpStatusCode.OK, """{ "id": "ev1", "etag": "\"7\"", "summary": "Close books", "start": { "date": "2026-12-01" } }""",
            capture: request => bodies.Add(request.Content!.ReadAsStringAsync().Result));
        var upsert = new ProviderEventUpsert(null, "Close <b>books</b>", new DateTime(2026, 12, 1, 17, 30, 0, DateTimeKind.Utc), "work-management.board-item", ItemId);

        var made = await client.PutEventAsync(IntegrationProvider.Google, Token, "team@example.com", upsert, default);

        made.Outcome.Should().Be(ProviderOutcome.Success);
        made.Value.Should().Be(new ProviderEventWritten("ev1", "\"7\"", "Close books", new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc)));
        var post = requests.Should().ContainSingle().Subject;
        post.Method.Should().Be(HttpMethod.Post);
        post.RequestUri!.AbsoluteUri.Should().Be("https://www.googleapis.com/calendar/v3/calendars/team%40example.com/events");
        var sent = bodies.Single();
        sent.Should().Contain("\"summary\":\"Close books\"").And.Contain("\"date\":\"2026-12-01\"").And.Contain("\"date\":\"2026-12-02\"").And.Contain("\"status\":\"confirmed\"");
        sent.Should().Contain(ItemId.ToString("D")).And.Contain("work-management.board-item");
        post.Headers.Authorization!.Parameter.Should().Be(Token);

        sent.Should().NotContain("dateTime");

        var changes = new List<string>();
        var (patchClient, patches) = ClientAnswering(HttpStatusCode.OK, """{ "id": "ev1", "etag": "\"8\"" }""",
            capture: request => changes.Add(request.Content!.ReadAsStringAsync().Result));
        await patchClient.PutEventAsync(IntegrationProvider.Google, Token, "team@example.com", upsert with { ExternalEventId = "ev/1" }, default);
        patches.Single().Method.Should().Be(HttpMethod.Patch);
        patches.Single().RequestUri!.AbsoluteUri.Should().EndWith("/events/ev%2F1");
        // The event may have been made timed at the provider: a change clears the time, or Google keeps both and refuses.
        using var change = System.Text.Json.JsonDocument.Parse(changes.Single());
        foreach (var (name, date) in new[] { ("start", "2026-12-01"), ("end", "2026-12-02") })
        {
            var value = change.RootElement.GetProperty(name);
            value.GetProperty("date").GetString().Should().Be(date);
            value.GetProperty("dateTime").ValueKind.Should().Be(System.Text.Json.JsonValueKind.Null);
            value.GetProperty("timeZone").ValueKind.Should().Be(System.Text.Json.JsonValueKind.Null);
        }
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, ProviderOutcome.AuthorizationFailed)]
    [InlineData(HttpStatusCode.TooManyRequests, ProviderOutcome.RateLimited)]
    [InlineData(HttpStatusCode.InternalServerError, ProviderOutcome.Retryable)]
    [InlineData(HttpStatusCode.BadRequest, ProviderOutcome.Terminal)]
    public async Task PutEvent_AnswersAFailureAsAClosedOutcome_WithoutTheProviderText(HttpStatusCode status, ProviderOutcome expected)
    {
        var (client, _) = ClientAnswering(status, "secret provider text");

        var result = await client.PutEventAsync(
            IntegrationProvider.Google, Token, "c", new ProviderEventUpsert(null, "T", DateTime.UtcNow, "k", ItemId), default);

        result.Outcome.Should().Be(expected);
        result.Value.Should().BeNull();
    }

    [Fact]
    public void Plain_LimitsLengthAndDropsControlCharacters()
    {
        GoogleCalendarProviderClient.Plain(new string('x', 900))!.Length.Should().Be(GoogleCalendarProviderClient.MaxTitleLength);
        GoogleCalendarProviderClient.Plain("a\u0000b\nc")!.Should().Be("abc");
        GoogleCalendarProviderClient.Plain("<p></p>").Should().BeNull();
    }

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(respond(request));
    }
}
