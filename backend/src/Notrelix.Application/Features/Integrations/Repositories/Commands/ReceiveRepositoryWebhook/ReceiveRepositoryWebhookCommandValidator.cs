namespace Notrelix.Application.Features.Integrations.Repositories.Commands.ReceiveRepositoryWebhook;

public sealed class ReceiveRepositoryWebhookCommandValidator : AbstractValidator<ReceiveRepositoryWebhookCommand>
{
    public ReceiveRepositoryWebhookCommandValidator()
    {
        RuleFor(x => x.WebhookPath).NotEmpty().MaximumLength(64);
        RuleFor(x => x.EventName).NotEmpty().MaximumLength(50);
        RuleFor(x => x.Signature).NotEmpty().MaximumLength(100);
        RuleFor(x => x.RawBody).NotEmpty();
    }
}
