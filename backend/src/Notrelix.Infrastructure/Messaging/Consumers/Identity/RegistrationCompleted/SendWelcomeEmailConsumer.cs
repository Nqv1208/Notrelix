using Notrelix.Application.Events.Identity;
using Notrelix.Infrastructure.Configuration;

namespace Notrelix.Infrastructure.Messaging.Consumers.Identity.RegistrationCompleted;

[OrderingNotApplicable("Queues one welcome email per user through a per-user deduplication key from a single registration fact; there is no sibling message to order against.")]
public sealed class SendWelcomeEmailConsumer : IConsumer<IdentityRegistrationCompletedIntegrationEventV1>
{
    private readonly IEmailOutboxWriter _emailOutboxWriter;
    private readonly IOptions<FrontendOptions> _frontend;
    private readonly ILogger<SendWelcomeEmailConsumer> _logger;

    public SendWelcomeEmailConsumer(
        IEmailOutboxWriter emailOutboxWriter,
        IOptions<FrontendOptions> frontend,
        ILogger<SendWelcomeEmailConsumer> logger)
    {
        _emailOutboxWriter = emailOutboxWriter;
        _frontend = frontend;
        _logger = logger;
    }

    public async Task Consume(
        ConsumeContext<IdentityRegistrationCompletedIntegrationEventV1> context)
    {
        var msg = context.Message;

        var displayName = string.IsNullOrWhiteSpace(msg.DisplayName)
            ? msg.Email
            : msg.DisplayName.Trim();
        var appBase = _frontend.AppBaseUrlOrNull();
        var appUrl = appBase is null ? null : appBase + "/";

        await _emailOutboxWriter.QueueRenderedEmailAsync(
            new QueueRenderedEmailRequest(
                DeduplicationKey: $"welcome-email:{msg.UserId}",
                RecipientEmail: msg.Email,
                RecipientName: displayName,
                Subject: "Welcome to Notrelix!",
                BodyHtml: EmailTemplateService.Welcome(displayName, appUrl),
                BodyText: appUrl is null ? "Welcome to Notrelix!" : $"Welcome to Notrelix! Open it here: {appUrl}",
                WorkspaceId: null,
                RecipientUserId: msg.UserId,
                SourceContext: "identity",
                TemplateKey: "welcome-email",
                TemplateVersion: 1,
                SourceEventId: msg.SourceEventId,
                SourceMessageId: context.MessageId),
            context.CancellationToken);

        _logger.LogInformation(
            "[Identity] RegistrationCompleted: UserId={UserId}, Email={Email}",
            msg.UserId, msg.Email);
    }
}
