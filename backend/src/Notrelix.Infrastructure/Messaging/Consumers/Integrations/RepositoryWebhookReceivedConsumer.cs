using Notrelix.Application.Events.Integrations;
using Notrelix.Application.Features.Integrations.Execution;
using Notrelix.Application.Features.Integrations.Repositories;
using Notrelix.Application.Features.Integrations.Repositories.Commands.ReceiveRepositoryWebhook;
using Notrelix.Application.Features.Integrations.Repositories.Sync;
using Notrelix.Infrastructure.Data;
using Notrelix.Infrastructure.Integrations.Webhooks;

namespace Notrelix.Infrastructure.Messaging.Consumers.Integrations;

/// <summary>
/// Turns a stored, verified GitHub delivery into the internal fact, under the link's tenant and only while the person who
/// connected may still run the integration. A redelivery finds the receipt terminal and does nothing.
/// </summary>
[OrderingNotApplicable("Each message handles one durably claimed delivery whose receipt state is the reconciliation truth.")]
public sealed class RepositoryWebhookReceivedConsumer(
    ApplicationDbContext db,
    ISecretEncryptor encryptor,
    IIntegrationExecutionPrincipal principal,
    IIntegrationEventCollector events,
    RepositoryIssueSync issues,
    IDateTimeProvider clock) : IConsumer<RepositoryWebhookReceivedV1>
{
    public async Task Consume(ConsumeContext<RepositoryWebhookReceivedV1> context)
    {
        var message = context.Message;
        var ct = context.CancellationToken;
        var receipt = await db.InboundWebhookReceipts.FirstOrDefaultAsync(
            r => r.Id == message.ReceiptId && r.WorkspaceId == message.WorkspaceId && r.Provider == ReceiveRepositoryWebhookCommandHandler.Provider, ct);
        if (receipt is null || receipt.Status != "Captured") return;

        var link = await db.RepositoryLinks.FirstOrDefaultAsync(
            l => l.Id == message.RepositoryId && l.WorkspaceId == message.WorkspaceId && l.DeletedAt == null, ct);
        if (link is null || link.ConnectionId != receipt.ConnectionId)
        {
            receipt.MarkBlocked("the repository is no longer linked", clock.UtcNow);
        }
        else if (await principal.ResolveAsync(link.WorkspaceId, link.ConnectionId, ct) is { Succeeded: false } refused)
        {
            receipt.MarkBlocked(refused.TypedErrors[0].Code, clock.UtcNow);
            if (link.BoardId is not null) link.NoteSync(refused.TypedErrors[0].Code);
        }
        else
        {
            var rawBody = encryptor.Unprotect(receipt.ProtectedPayload!, CalendarWebhookIntake.PayloadProtectionPurpose);
            if (RepositoryEventKinds.Of(message.ProviderEventName, rawBody) is { } kind)
            {
                // The receipt is the fact's identity, so a repeat can never start a rule twice.
                events.Add(new ProviderEventReceivedV1(
                    receipt.Id, link.Id, kind, message.AccountIdValue, message.WorkspaceIdValue, clock.UtcNow, message.CorrelationId));
            }

            if (message.ProviderEventName == "issues" && RepositoryIssueText.Read(rawBody) is { } delivery)
                await issues.ApplyAsync(link, delivery.Action, delivery.Issue, ct);

            receipt.MarkProcessed(clock.UtcNow);
        }

        await db.SaveChangesAsync(ct);
    }
}

public sealed class RepositoryWebhookReceivedConsumerDefinition : ConsumerDefinition<RepositoryWebhookReceivedConsumer>
{
    public RepositoryWebhookReceivedConsumerDefinition()
    {
        EndpointName = "notrelix-integrations-repository-webhook-received-v1";
        ConcurrentMessageLimit = 4;
    }

    protected override void ConfigureConsumer(
        IReceiveEndpointConfigurator endpointConfigurator,
        IConsumerConfigurator<RepositoryWebhookReceivedConsumer> consumerConfigurator,
        IRegistrationContext context)
    {
        endpointConfigurator.PrefetchCount = 8;
        endpointConfigurator.UseMessageRetry(r => r.Interval(3, TimeSpan.FromMilliseconds(200)));
    }
}
