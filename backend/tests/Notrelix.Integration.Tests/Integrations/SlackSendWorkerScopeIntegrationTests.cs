using System.Net;
using MassTransit;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Notrelix.Application.Common.Diagnostics;
using Notrelix.Application.Common.Models;
using Notrelix.Application.Events.Automation;
using Notrelix.Application.Features.Accounts.Public.Status;
using Notrelix.Application.Features.Automation.Executions.Services;
using Notrelix.Application.Features.Integrations.Execution;
using Notrelix.Application.Features.Integrations.N8n.Providers;
using Notrelix.Application.Features.Integrations.N8n.Services;
using Notrelix.Application.Features.Integrations.Public.Secrets;
using Notrelix.Domain.Automation.Executions;
using Notrelix.Domain.Automation.Rules;
using Notrelix.Domain.Automation.RulesEngine;
using Notrelix.Domain.Integrations.Connections;
using Notrelix.Domain.Integrations.Webhooks;
using Notrelix.Domain.SharedKernel;
using Notrelix.Infrastructure.Data.Rls;
using Notrelix.Infrastructure.Integrations.Slack;
using Notrelix.Infrastructure.Messaging;
using Notrelix.Infrastructure.Messaging.Consumers.Automation;
using Notrelix.Infrastructure.Observability.Metrics;
using Notrelix.Infrastructure.Options;
using Notrelix.Integration.Tests.Containers;
using Notrelix.Integration.Tests.Rls;
using Notrelix.Testing.Application.Fakes;

namespace Notrelix.Integration.Tests.Integrations;

/// <summary>
/// The Slack send of an automation step, through the real N8nDispatchConsumer, on the worker database role that production
/// runs as, with row-level security enforced. The HTTP call is a fake Slack. Proves the send reads and records its rows
/// inside the tenant scope (not the owner role), posts once, never posts another workspace's connection, skips a paused
/// connection, and does not post again on redelivery or after an interrupted attempt.
/// </summary>
[Collection("DatabaseAppRole")]
[Trait("Category", "RlsAppRole")]
public sealed class SlackSendWorkerScopeIntegrationTests : IAsyncLifetime
{
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;
    private const string SecretReference = "slack-worker-scope-ref";
    private const string Token = "xoxb-worker-scope-token";

    private readonly AppRoleTestContainer _fixture;
    private AppRoleTenant _a = null!;
    private AppRoleTenant _b = null!;

    public SlackSendWorkerScopeIntegrationTests(AppRoleTestContainer fixture) => _fixture = fixture;

    public async Task InitializeAsync()
    {
        await _fixture.ResetAsync();
        _a = await AppRoleTenants.SeedAsync(_fixture, "slack-a@example.com", "Aaa", "hash");
        _b = await AppRoleTenants.SeedAsync(_fixture, "slack-b@example.com", "Bbb", "hash");
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task HappyPath_PostsExactlyOnce_AndWritesTheRowsUnderTheWorkerRole()
    {
        var connection = await SeedSlackConnectionAsync(_a, paused: false);
        var (rule, execution) = await SeedRunAsync(_a, connection.Id);
        var slack = new FakeSlack(HttpStatusCode.OK, "{\"ok\":true}");

        await ConsumeAsync(slack, rule, execution);

        slack.Calls.Should().Be(1);
        (await LoadExecutionAsync(execution.Id)).Status.Should().Be(AutomationExecutionStatus.Succeeded);
        var log = await LoadLogAsync(execution.Id);
        log.Status.Should().Be(OutboundDeliveryStatus.Sent);
        log.AttemptCount.Should().Be(1);
    }

    [Fact]
    public async Task AConnectionOfAnotherWorkspace_IsNeverUsed()
    {
        var foreign = await SeedSlackConnectionAsync(_b, paused: false);
        var (rule, execution) = await SeedRunAsync(_a, foreign.Id);
        var slack = new FakeSlack(HttpStatusCode.OK, "{\"ok\":true}");

        await ConsumeAsync(slack, rule, execution);

        slack.Calls.Should().Be(0);
        (await LoadExecutionAsync(execution.Id)).Status.Should().Be(AutomationExecutionStatus.Skipped);
    }

    [Fact]
    public async Task APausedConnection_IsSkippedWithAReason_AndNothingIsSent()
    {
        var connection = await SeedSlackConnectionAsync(_a, paused: true);
        var (rule, execution) = await SeedRunAsync(_a, connection.Id);
        var slack = new FakeSlack(HttpStatusCode.OK, "{\"ok\":true}");

        await ConsumeAsync(slack, rule, execution);

        slack.Calls.Should().Be(0);
        var run = await LoadExecutionAsync(execution.Id);
        run.Status.Should().Be(AutomationExecutionStatus.Skipped);
        (await LoadLogAsync(execution.Id)).SkipReason.Should().Be(OutboundDeliverySkipReason.ConnectionPaused);
    }

    [Fact]
    public async Task ARedelivery_DoesNotPostAgain()
    {
        var connection = await SeedSlackConnectionAsync(_a, paused: false);
        var (rule, execution) = await SeedRunAsync(_a, connection.Id);
        var slack = new FakeSlack(HttpStatusCode.OK, "{\"ok\":true}");
        var message = NewMessage(rule, execution, _a);

        await ConsumeMessageAsync(slack, message);
        await ConsumeMessageAsync(slack, message);

        slack.Calls.Should().Be(1);
        (await LoadExecutionAsync(execution.Id)).Status.Should().Be(AutomationExecutionStatus.Succeeded);
    }

    [Fact]
    public async Task AnInterruptedAttempt_SettlesAsOutcomeUnknown_AndIsNeverPostedAgain()
    {
        var connection = await SeedSlackConnectionAsync(_a, paused: false);
        var (rule, execution) = await SeedRunAsync(_a, connection.Id);
        await SeedInterruptedLogAsync(_a, connection.Id, execution.Id);
        var slack = new FakeSlack(HttpStatusCode.OK, "{\"ok\":true}");

        await ConsumeAsync(slack, rule, execution);

        slack.Calls.Should().Be(0);
        var run = await LoadExecutionAsync(execution.Id);
        run.Status.Should().Be(AutomationExecutionStatus.Failed);
        run.FailureClass.Should().Be(AutomationFailureClass.OutcomeUnknown);
    }

    // ---- harness -------------------------------------------------------------------------------------------------

    private async Task<IntegrationConnection> SeedSlackConnectionAsync(AppRoleTenant tenant, bool paused)
    {
        await using var seed = _fixture.CreateOwnerContext(SystemTenant());
        var connection = IntegrationConnection.Create(
            tenant.AccountId, tenant.WorkspaceId, IntegrationProvider.Slack, tenant.User.Id, Now,
            providerAccountId: "T0001", expiresAt: Now.AddHours(12));
        connection.RotateSecret("1", SecretRef.Create(SecretReference), tenant.User.Id, Now);
        connection.AddScope("chat:write", tenant.User.Id, Now);
        if (paused) connection.Pause(tenant.User.Id, Now);
        seed.IntegrationConnections.Add(connection);
        seed.IntegrationSecretVersions.Add(IntegrationSecretVersion.Create(
            connection.Id, "1", SecretRef.Create(SecretReference), Now));
        await seed.SaveChangesAsync();
        return connection;
    }

    private async Task<(AutomationRule Rule, AutomationExecution Execution)> SeedRunAsync(AppRoleTenant tenant, Guid connectionId)
    {
        await using var seed = _fixture.CreateOwnerContext(SystemTenant());
        var config = AutomationConfiguration.Create(
            AutomationTriggerDefinition.Create("ItemCreated"),
            AutomationActionDefinition.Create(
                "SlackMessage",
                $$"""{"connectionId":"{{connectionId}}","channel":"#ops","text":"Shipped <!channel> & done"}"""));
        var rule = AutomationRule.Create(tenant.AccountId, tenant.WorkspaceId, "slack", config, tenant.User.Id, Now);
        rule.Enable(tenant.User.Id, Now);
        seed.AutomationRules.Add(rule);
        var execution = AutomationExecution.Create(tenant.AccountId, tenant.WorkspaceId, rule.Id, Guid.CreateVersion7(), Now);
        seed.AutomationExecutions.Add(execution);
        await seed.SaveChangesAsync();
        return (rule, execution);
    }

    private async Task SeedInterruptedLogAsync(AppRoleTenant tenant, Guid connectionId, Guid operationId)
    {
        await using var seed = _fixture.CreateOwnerContext(SystemTenant());
        var log = OutboundDeliveryLogEntry.Create(
            operationId, tenant.AccountId, tenant.WorkspaceId, connectionId, "automation.slack_message", Now);
        log.StartAttempt(1, Now);
        seed.OutboundDeliveryLog.Add(log);
        await seed.SaveChangesAsync();
    }

    private async Task ConsumeAsync(FakeSlack slack, AutomationRule rule, AutomationExecution execution) =>
        await ConsumeMessageAsync(slack, NewMessage(rule, execution, _a));

    private static N8nDispatchRequestedV1 NewMessage(AutomationRule rule, AutomationExecution execution, AppRoleTenant tenant) =>
        new(Guid.CreateVersion7(), execution.Id, rule.Id, tenant.AccountId, tenant.WorkspaceId, Now, Guid.CreateVersion7());

    /// <summary>One delivery through the real consumer, on a worker-role context (the production role).</summary>
    private async Task ConsumeMessageAsync(FakeSlack slack, N8nDispatchRequestedV1 message)
    {
        await using var context = _fixture.CreateWorkerContext(SystemTenant());
        var clock = new FixedClock(Now);
        var rls = new RlsSessionContext(
            context, Options.Create(new Notrelix.Application.Common.Data.Rls.RlsOptions { SetSessionContext = true }), SystemTenant());

        var secrets = new Moq.Mock<IIntegrationSecretStore>();
        secrets.Setup(s => s.ReadAsync(SecretReference, It.IsAny<CancellationToken>()))
            .ReturnsAsync($"{{\"accessToken\":\"{Token}\",\"refreshToken\":null}}");
        var principal = new Moq.Mock<IIntegrationExecutionPrincipal>();
        principal.Setup(p => p.ResolveAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IntegrationPrincipal>.Success(
                new IntegrationPrincipal(message.AccountIdValue, message.WorkspaceIdValue, Guid.Empty, Guid.CreateVersion7())));
        var accounts = new Moq.Mock<IAccountStatusFacts>();
        accounts.Setup(a => a.GetAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync(AccountStatusFact.Active);

        var slackActions = new SlackMessageActions(
            context, rls, secrets.Object, principal.Object, accounts.Object,
            new HttpClient(slack), clock, NullLogger<SlackMessageActions>.Instance);
        var useCase = new N8nDispatchUseCase(
            context, new N8nWebhookActions(Moq.Mock.Of<IN8nClient>()), slackActions, clock);
        var consumer = new N8nDispatchConsumer(
            useCase, context, rls,
            new MessageDeduplicationStore(context, clock, new MetricsService()),
            clock, NullLogger<N8nDispatchConsumer>.Instance,
            Options.Create(new N8nOptions()), new PipelineMetrics());

        var consumeContext = new Moq.Mock<ConsumeContext<N8nDispatchRequestedV1>>();
        consumeContext.SetupGet(c => c.Message).Returns(message);
        consumeContext.SetupGet(c => c.CancellationToken).Returns(CancellationToken.None);
        await consumer.Consume(consumeContext.Object);
    }

    private async Task<AutomationExecution> LoadExecutionAsync(Guid id)
    {
        await using var probe = _fixture.CreateOwnerContext(SystemTenant());
        return await probe.AutomationExecutions.IgnoreQueryFilters().SingleAsync(x => x.Id == id);
    }

    private async Task<OutboundDeliveryLogEntry> LoadLogAsync(Guid operationId)
    {
        await using var probe = _fixture.CreateOwnerContext(SystemTenant());
        return await probe.OutboundDeliveryLog.IgnoreQueryFilters().SingleAsync(x => x.Id == operationId);
    }

    private static FakeCurrentTenantContext SystemTenant()
    {
        var tenant = new FakeCurrentTenantContext();
        tenant.SetSystem();
        return tenant;
    }

    private sealed class FixedClock(DateTimeOffset now) : IDateTimeProvider
    {
        public DateTimeOffset UtcNow => now;
    }

    /// <summary>A fake Slack: counts the posts it receives and answers the given status and body.</summary>
    private sealed class FakeSlack(HttpStatusCode status, string body) : HttpMessageHandler
    {
        public int Calls { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(new HttpResponseMessage(status)
            {
                Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json"),
            });
        }
    }
}
