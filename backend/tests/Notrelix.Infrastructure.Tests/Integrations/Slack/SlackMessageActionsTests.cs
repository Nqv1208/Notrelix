using Notrelix.Application.Features.Integrations.Public.SlackMessaging;
using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Accounts.Public.Status;
using Notrelix.Application.Features.Integrations.Execution;
using Notrelix.Application.Features.Integrations.Public.Commands;
using Notrelix.Application.Features.Integrations.Public.Secrets;
using Notrelix.Domain.Governance.Roles;
using Notrelix.Domain.Integrations.Connections;
using Notrelix.Domain.Integrations.Webhooks;
using Notrelix.Domain.SharedKernel;
using Notrelix.Infrastructure.Data;
using Notrelix.Infrastructure.Data.Projections.Search;
using Notrelix.Infrastructure.Integrations.Slack;

namespace Notrelix.Infrastructure.Tests.Integrations.Slack;

/// <summary>
/// The Automation Slack message (UC-INT-F03) against a fake Slack: one post, a replay posts nothing, a skip never sends,
/// the text is escaped, and only proven "not posted" answers are retried.
/// </summary>
public sealed class SlackMessageActionsTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 8, 9, 0, 0, TimeSpan.Zero);
    private const string Reference = "slack-ref-1";
    private const string Token = "xoxb-test-token-value";

    private sealed class Harness
    {
        public required ApplicationDbContext Db { get; init; }
        public required IntegrationConnection Connection { get; init; }
        public List<string> Bodies { get; } = [];
        public List<string> Urls { get; } = [];
        public Func<HttpResponseMessage> Answer { get; set; } = () => Ok("{\"ok\":true}");
        public Guid WorkspaceId => Connection.WorkspaceId;
        public Guid AccountId => Connection.AccountId;
    }

    private static Harness Seed(bool withScope = true, Action<IntegrationConnection>? shape = null)
    {
        var db = CreateContext();
        var accountId = Guid.CreateVersion7();
        var workspaceId = Guid.CreateVersion7();
        var actor = Guid.CreateVersion7();
        var connection = IntegrationConnection.Create(
            accountId, workspaceId, IntegrationProvider.Slack, actor, Now, providerAccountId: "T0001", expiresAt: Now.AddHours(12));
        connection.RotateSecret("1", SecretRef.Create(Reference), actor, Now);
        if (withScope) connection.AddScope("chat:write", actor, Now);
        shape?.Invoke(connection);
        db.IntegrationConnections.Add(connection);
        db.IntegrationSecretVersions.Add(IntegrationSecretVersion.Create(connection.Id, "1", SecretRef.Create(Reference), Now));
        db.SaveChanges();
        return new Harness { Db = db, Connection = connection };
    }

    private static async Task<T> With<T>(Harness h, Func<SlackMessageActions, Task<T>> act)
    {
        var secrets = new Mock<IIntegrationSecretStore>();
        secrets.Setup(s => s.ReadAsync(Reference, It.IsAny<CancellationToken>()))
            .ReturnsAsync($"{{\"accessToken\":\"{Token}\",\"refreshToken\":null}}");
        var principal = new Mock<IIntegrationExecutionPrincipal>();
        principal.Setup(p => p.ResolveAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IntegrationPrincipal>.Success(
                new IntegrationPrincipal(h.AccountId, h.WorkspaceId, h.Connection.Id, Guid.CreateVersion7())));
        var accounts = new Mock<IAccountStatusFacts>();
        accounts.Setup(a => a.GetAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync(AccountStatusFact.Active);

        var actions = new SlackMessageActions(
            h.Db, Mock.Of<Notrelix.Application.Common.Data.Rls.IRlsSessionContext>(), secrets.Object, principal.Object, accounts.Object,
            new HttpClient(new Handler(request =>
            {
                h.Urls.Add(request.RequestUri!.ToString());
                h.Bodies.Add(request.Content!.ReadAsStringAsync().GetAwaiter().GetResult());
                return h.Answer();
            })),
            new FixedClock(), NullLogger<SlackMessageActions>.Instance);

        return await act(actions);
    }

    private static Task<N8nWebhookDispatchResult?> Reconcile(Harness h, Guid operationId) =>
        With(h, actions => actions.ReconcileAsync(h.WorkspaceId, operationId, CancellationToken.None));

    private static async Task<N8nWebhookDispatchResult> Post(
        Harness h, Guid? operationId = null, Guid? connectionId = null, string text = "Ship <!channel> & @here") =>
        await With(h, actions => actions.PostMessageAsync(
            new SlackMessageRequest(h.WorkspaceId, h.AccountId, operationId ?? Guid.CreateVersion7(), connectionId ?? h.Connection.Id, "#ops", text),
            CancellationToken.None));

    [Fact]
    public async Task Posts_once_to_the_fixed_address_with_the_text_escaped_and_no_mention_parsing()
    {
        var h = Seed();

        var result = await Post(h);

        result.Outcome.Should().Be(N8nWebhookOutcome.Succeeded);
        h.Urls.Should().ContainSingle().Which.Should().Be("https://slack.com/api/chat.postMessage");
        using var body = JsonDocument.Parse(h.Bodies.Single());
        body.RootElement.GetProperty("text").GetString().Should().Be("Ship &lt;!channel&gt; &amp; @here");
        body.RootElement.GetProperty("channel").GetString().Should().Be("ops");
        body.RootElement.GetProperty("parse").GetString().Should().Be("none");
        body.RootElement.GetProperty("link_names").GetBoolean().Should().BeFalse();
        h.Bodies.Single().Should().NotContain(Token);
    }

    [Fact]
    public async Task A_replayed_operation_posts_nothing_again()
    {
        var h = Seed();
        var operation = Guid.CreateVersion7();

        await Post(h, operation);
        var replay = await Post(h, operation);

        h.Bodies.Should().HaveCount(1);
        replay.Outcome.Should().Be(N8nWebhookOutcome.Succeeded);
    }

    [Fact]
    public void Escaping_neutralises_markup_and_mentions()
    {
        SlackMessageActions.EscapeForSlack("<https://x.example|a> <!here> & <@U1>").Should()
            .Be("&lt;https://x.example|a&gt; &lt;!here&gt; &amp; &lt;@U1&gt;");
    }

    [Theory]
    [InlineData("Paused")]
    [InlineData("Revoked")]
    [InlineData("Expired")]
    public async Task A_connection_that_cannot_post_is_skipped_with_a_reason_and_nothing_is_sent(string state)
    {
        var h = Seed(shape: c =>
        {
            if (state == "Paused") c.Pause(Guid.CreateVersion7(), Now);
            if (state == "Revoked") c.Disconnect(Guid.CreateVersion7(), Now);
            if (state == "Expired") c.MarkExpired(null, Now);
        });

        var result = await Post(h);

        result.Outcome.Should().Be(N8nWebhookOutcome.Skipped);
        h.Bodies.Should().BeEmpty();
        var log = await h.Db.OutboundDeliveryLog.SingleAsync();
        log.Status.Should().Be(OutboundDeliveryStatus.Skipped);
    }

    [Fact]
    public async Task A_connection_in_another_workspace_is_not_used()
    {
        var h = Seed();

        var result = await Post(h, connectionId: Guid.CreateVersion7());

        result.Outcome.Should().Be(N8nWebhookOutcome.Skipped);
        h.Bodies.Should().BeEmpty();
    }

    [Fact]
    public async Task A_grant_without_chat_write_fails_with_a_clear_reason_and_sends_nothing()
    {
        var h = Seed(withScope: false);

        var result = await Post(h);

        result.Outcome.Should().Be(N8nWebhookOutcome.TerminalFailure);
        result.Error.Should().Contain("chat:write");
        h.Bodies.Should().BeEmpty();
    }

    [Fact]
    public async Task A_rate_limited_answer_is_retried_under_the_same_identity_and_a_server_error_is_never_resent()
    {
        var h = Seed();
        h.Answer = () => new HttpResponseMessage((HttpStatusCode)429);
        var operation = Guid.CreateVersion7();

        var first = await Post(h, operation);
        first.Outcome.Should().Be(N8nWebhookOutcome.RetryableFailure);
        var log = await h.Db.OutboundDeliveryLog.SingleAsync();
        log.Status.Should().Be(OutboundDeliveryStatus.Retrying);

        h.Answer = () => new HttpResponseMessage(HttpStatusCode.InternalServerError);
        var second = await Post(h, operation);
        second.Outcome.Should().Be(N8nWebhookOutcome.UnknownOutcome);

        h.Answer = () => Ok("{\"ok\":true}");
        var third = await Post(h, operation);
        third.Outcome.Should().Be(N8nWebhookOutcome.UnknownOutcome);
        h.Bodies.Should().HaveCount(2, "the unknown outcome is recorded and the third call is a replay");
    }

    [Fact]
    public async Task A_refused_grant_fails_without_echoing_the_token()
    {
        var h = Seed();
        h.Answer = () => Ok("{\"ok\":false,\"error\":\"invalid_auth\"}");

        var result = await Post(h);

        result.Outcome.Should().Be(N8nWebhookOutcome.TerminalFailure);
        result.Error.Should().NotContain(Token).And.Contain("Reconnect");
        (await h.Db.OutboundDeliveryLog.SingleAsync()).FailureClass.Should().Be(OutboundDeliveryFailureClass.GrantRefused);
    }

    [Fact]
    public async Task Reconciling_a_send_answers_with_its_record_and_sends_nothing()
    {
        var h = Seed();
        var sent = Guid.CreateVersion7();
        await Post(h, sent);
        var silent = Guid.CreateVersion7();
        var entry = OutboundDeliveryLogEntry.Create(silent, h.AccountId, h.WorkspaceId, h.Connection.Id, "automation.slack_message", Now);
        entry.StartAttempt(1, Now);
        h.Db.OutboundDeliveryLog.Add(entry);
        await h.Db.SaveChangesAsync();
        h.Urls.Clear();

        (await Reconcile(h, sent))!.Outcome.Should().Be(N8nWebhookOutcome.Succeeded);
        (await Reconcile(h, silent))!.Outcome.Should().Be(N8nWebhookOutcome.UnknownOutcome);
        entry.FailureClass.Should().Be(OutboundDeliveryFailureClass.OutcomeUnknown);
        (await Reconcile(h, Guid.CreateVersion7())).Should().BeNull("this operation is no Slack send");
        h.Urls.Should().BeEmpty();
    }

    [Fact]
    public async Task A_timeout_is_an_unknown_outcome_and_is_not_sent_again()
    {
        var h = Seed();
        var operation = Guid.CreateVersion7();
        var calls = 0;
        var secrets = new Mock<IIntegrationSecretStore>();
        secrets.Setup(s => s.ReadAsync(Reference, It.IsAny<CancellationToken>())).ReturnsAsync($"{{\"accessToken\":\"{Token}\"}}");
        var principal = new Mock<IIntegrationExecutionPrincipal>();
        principal.Setup(p => p.ResolveAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IntegrationPrincipal>.Success(new IntegrationPrincipal(h.AccountId, h.WorkspaceId, h.Connection.Id, Guid.CreateVersion7())));
        var accounts = new Mock<IAccountStatusFacts>();
        accounts.Setup(a => a.GetAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync(AccountStatusFact.Active);
        var actions = new SlackMessageActions(
            h.Db, Mock.Of<Notrelix.Application.Common.Data.Rls.IRlsSessionContext>(), secrets.Object, principal.Object, accounts.Object,
            new HttpClient(new Handler(_ =>
            {
                calls++;
                throw new HttpRequestException("connection reset");
            })),
            new FixedClock(), NullLogger<SlackMessageActions>.Instance);
        var request = new SlackMessageRequest(h.WorkspaceId, h.AccountId, operation, h.Connection.Id, "#ops", "hello");

        (await actions.PostMessageAsync(request, CancellationToken.None)).Outcome.Should().Be(N8nWebhookOutcome.UnknownOutcome);
        (await actions.PostMessageAsync(request, CancellationToken.None)).Outcome.Should().Be(N8nWebhookOutcome.UnknownOutcome);
        calls.Should().Be(1);
    }

    private static HttpResponseMessage Ok(string json) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json"),
    };

    private sealed class FixedClock : IDateTimeProvider
    {
        public DateTimeOffset UtcNow => Now;
    }

    private sealed class Handler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(respond(request));
    }

    private static ApplicationDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase($"Notrelix-slack-send-{Guid.NewGuid():N}")
            .ConfigureWarnings(w => w.Ignore(RelationalEventId.PendingModelChangesWarning))
            .Options;
        var tenant = new Notrelix.Testing.Application.Fakes.FakeCurrentTenantContext();
        tenant.SetSystem();
        return new TestApplicationDbContext(options, tenant);
    }

    private sealed class TestApplicationDbContext(DbContextOptions<ApplicationDbContext> options, Notrelix.Application.Common.Context.ICurrentTenantContext tenant)
        : ApplicationDbContext(options, tenant)
    {
        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);
            modelBuilder.Entity<CustomRole>().Ignore(x => x.Permissions);
            modelBuilder.Entity<SearchDocumentRecord>().Ignore(x => x.SearchVector);
        }
    }
}
