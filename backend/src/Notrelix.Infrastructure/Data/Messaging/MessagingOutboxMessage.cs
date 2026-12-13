using System.Text.Json;

namespace Notrelix.Infrastructure.Data.Messaging;

public sealed class MessagingOutboxMessage
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public Guid Id { get; private set; }
    public Guid EventId { get; private set; }
    public Guid? SourceEventId { get; private set; }
    public string SourceContext { get; private set; } = null!;
    public string MessageName { get; private set; } = null!;
    public int SchemaVersion { get; private set; } = 1;
    public string? Destination { get; private set; }
    public string ContentType { get; private set; } = "application/json";
    public string? SubjectType { get; private set; }
    public Guid? SubjectId { get; private set; }
    public string? AggregateType { get; private set; }
    public Guid? AggregateId { get; private set; }
    public Guid? WorkspaceId { get; private set; }
    public Guid? AccountId { get; private set; }
    public Guid? ActorUserId { get; private set; }
    public string? CorrelationId { get; private set; }
    public string? CausationId { get; private set; }
    public string? PartitionKey { get; private set; }
    public string? ResourceKind { get; private set; }
    public Guid? ResourceId { get; private set; }
    public string? StreamKey { get; private set; }
    public long? StreamVersion { get; private set; }
    public JsonDocument PayloadJson { get; private set; } = null!;
    public JsonDocument HeadersJson { get; private set; } = JsonDocument.Parse("{}");
    public JsonDocument MetadataJson { get; private set; } = JsonDocument.Parse("{}");
    public string Status { get; private set; } = "Pending";
    public int RetryCount { get; private set; }
    public int MaxRetries { get; private set; } = 5;
    public DateTimeOffset NextAttemptAt { get; private set; }
    public DateTimeOffset? ProcessingStartedAt { get; private set; }
    public string? LockedBy { get; private set; }
    public Guid? LockId { get; private set; }
    public DateTimeOffset? LockedUntil { get; private set; }
    public DateTimeOffset? PublishedAt { get; private set; }
    public DateTimeOffset? ProcessedAt { get; private set; }
    public string? LastErrorCode { get; private set; }
    public string? ErrorMessage { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset? UpdatedAt { get; private set; }

    private MessagingOutboxMessage() { }

    public MessagingOutboxMessage(
        Guid eventId,
        Guid? sourceEventId,
        string sourceContext,
        string messageName,
        int schemaVersion,
        string? destination,
        string? subjectType,
        Guid? subjectId,
        string? aggregateType,
        Guid? aggregateId,
        Guid? workspaceId,
        Guid? accountId,
        Guid? actorUserId,
        string? correlationId,
        string? causationId,
        string? partitionKey,
        JsonDocument payloadJson,
        JsonDocument? headersJson,
        JsonDocument? metadataJson,
        DateTimeOffset createdAt)
    {
        Id = Guid.CreateVersion7();
        EventId = eventId;
        SourceEventId = sourceEventId;
        SourceContext = sourceContext;
        MessageName = messageName;
        SchemaVersion = schemaVersion;
        Destination = destination;
        ContentType = "application/json";
        SubjectType = subjectType;
        SubjectId = subjectId;
        AggregateType = aggregateType;
        AggregateId = aggregateId;
        WorkspaceId = workspaceId;
        AccountId = accountId;
        ActorUserId = actorUserId;
        CorrelationId = correlationId;
        CausationId = causationId;
        PartitionKey = partitionKey;
        PayloadJson = payloadJson;
        HeadersJson = headersJson ?? JsonDocument.Parse("{}");
        MetadataJson = metadataJson ?? JsonDocument.Parse("{}");
        NextAttemptAt = createdAt;
        CreatedAt = createdAt;
    }

    public void MarkProcessing(DateTimeOffset now, Guid lockId)
    {
        Status = "Processing";
        ProcessingStartedAt = now;
        LockId = lockId;
        LockedUntil = now.AddSeconds(60);
        UpdatedAt = now;
    }

    public void MarkDeadLetter(string errorCode, string errorMessage, DateTimeOffset now)
    {
        // Dead-letter is not a separate status: the terminal state is
        // Status = 'Failed' with an exhausted retry budget. The dispatcher claim
        // guard (retry_count < max_retries) makes such rows permanently unclaimable.
        Status = "Failed";
        RetryCount = Math.Max(RetryCount, MaxRetries);
        LastErrorCode = errorCode;
        ErrorMessage = errorMessage;
        UpdatedAt = now;
    }

    public void MarkProcessed(DateTimeOffset now)
    {
        Status = "Processed";
        PublishedAt = now;
        ProcessedAt = now;
        UpdatedAt = now;
    }

    public void MarkFailed(string errorCode, string errorMessage, DateTimeOffset now)
    {
        RetryCount++;
        Status = "Failed";
        LastErrorCode = errorCode;
        ErrorMessage = errorMessage;
        UpdatedAt = now;

        // Once the retry budget is exhausted the row remains 'Failed' — that is
        // the durable dead-letter terminal state. The claim guard
        // (retry_count < max_retries) prevents any further attempts; recovery
        // operates on these rows directly.
        NextAttemptAt = now.AddSeconds(
            Math.Min(Math.Pow(2, RetryCount), 60));
    }

    public static MessagingOutboxMessage FromIntegrationEvent(
        IIntegrationEvent integrationEvent,
        DomainEvent sourceDomainEvent,
        DateTimeOffset now)
    {
        var payloadJson = JsonSerializer.SerializeToDocument(integrationEvent, integrationEvent.GetType(), JsonOptions);
        var message = new MessagingOutboxMessage(
            eventId: integrationEvent.EventId,
            sourceEventId: integrationEvent.SourceEventId,
            sourceContext: sourceDomainEvent.GetType().Namespace ?? "Notrelix.Domain",
            messageName: integrationEvent.MessageName,
            schemaVersion: integrationEvent.SchemaVersion,
            destination: null,
            subjectType: null,
            subjectId: null,
            aggregateType: null,
            aggregateId: null,
            workspaceId: integrationEvent.WorkspaceId,
            accountId: integrationEvent.AccountId,
            actorUserId: integrationEvent.ActorUserId,
            correlationId: integrationEvent.CorrelationId.ToString(),
            causationId: integrationEvent.CausationId?.ToString(),
            partitionKey: ResolvePartitionKey(integrationEvent),
            payloadJson: payloadJson,
            headersJson: null,
            metadataJson: null,
            createdAt: now);
        message.ApplyOrderedResource(integrationEvent);
        return message;
    }

    public static MessagingOutboxMessage FromIntegrationEvent(
        IIntegrationEvent integrationEvent,
        DateTimeOffset now)
    {
        var payloadJson = JsonSerializer.SerializeToDocument(integrationEvent, integrationEvent.GetType(), JsonOptions);
        var message = new MessagingOutboxMessage(
            eventId: integrationEvent.EventId,
            sourceEventId: integrationEvent.SourceEventId,
            sourceContext: DeriveSourceContext(integrationEvent),
            messageName: integrationEvent.MessageName,
            schemaVersion: integrationEvent.SchemaVersion,
            destination: null,
            subjectType: OutboxConstants.SubjectTypes.User,
            subjectId: integrationEvent.ActorUserId,
            aggregateType: OutboxConstants.AggregateTypes.User,
            aggregateId: integrationEvent.ActorUserId,
            workspaceId: integrationEvent.WorkspaceId,
            accountId: integrationEvent.AccountId,
            actorUserId: integrationEvent.ActorUserId,
            correlationId: integrationEvent.CorrelationId.ToString(),
            causationId: integrationEvent.CausationId?.ToString(),
            partitionKey: ResolvePartitionKey(integrationEvent),
            payloadJson: payloadJson,
            headersJson: null,
            metadataJson: null,
            createdAt: now);
        message.ApplyOrderedResource(integrationEvent);
        return message;
    }

    /// <summary>Puts the message on the ordered stream of its aggregate at the version the sequence handed out.</summary>
    public void AssignStream(string aggregateType, Guid aggregateId, string streamKey, long streamVersion)
    {
        AggregateType = aggregateType;
        AggregateId = aggregateId;
        StreamKey = streamKey;
        StreamVersion = streamVersion;
    }

    private void ApplyOrderedResource(IIntegrationEvent integrationEvent)
    {
        if (integrationEvent is not RealtimeResourceChangedV1 change)
            return;

        ResourceKind = change.ResourceKind;
        ResourceId = change.ResourceId;
        StreamKey = change.StreamKey;
        StreamVersion = change.StreamVersion;
    }

    private static string ResolvePartitionKey(IIntegrationEvent integrationEvent)
    {
        if (integrationEvent.WorkspaceId.HasValue)
            return integrationEvent.WorkspaceId.Value.ToString();
        if (integrationEvent.AccountId.HasValue)
            return integrationEvent.AccountId.Value.ToString();
        return integrationEvent.EventId.ToString();
    }

    private static string DeriveSourceContext(IIntegrationEvent integrationEvent)
    {
        var messageName = integrationEvent.MessageName;
        var dotIndex = messageName.IndexOf('.');
        if (dotIndex > 0)
        {
            var prefix = messageName[..dotIndex];
            return prefix switch
            {
                "identity" => OutboxConstants.SourceContexts.Identity,
                "account" => OutboxConstants.SourceContexts.Accounts,
                "workspace" => OutboxConstants.SourceContexts.Workspaces,
                "board" => OutboxConstants.SourceContexts.Work,
                "page" => OutboxConstants.SourceContexts.Docs,
                "comment" => OutboxConstants.SourceContexts.Collaboration,
                "mention" => OutboxConstants.SourceContexts.Collaboration,
                "permission" => OutboxConstants.SourceContexts.Governance,
                "role" => OutboxConstants.SourceContexts.Governance,
                "subscription" => OutboxConstants.SourceContexts.Billing,
                _ => OutboxConstants.SourceContexts.Integration,
            };
        }
        return OutboxConstants.SourceContexts.Integration;
    }
}
