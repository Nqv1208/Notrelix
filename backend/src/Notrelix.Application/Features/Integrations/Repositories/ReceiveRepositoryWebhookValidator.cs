namespace Notrelix.Application.Features.Integrations.Repositories;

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

public sealed class LinkRepositoryCommandValidator : AbstractValidator<LinkRepositoryCommand>
{
    public LinkRepositoryCommandValidator()
    {
        RuleFor(x => x.WorkspaceId).NotEmpty();
        RuleFor(x => x.ConnectionId).NotEmpty();
        RuleFor(x => x.Repository).NotEmpty().MaximumLength(RepositoryLink.MaxRepositoryLength);
    }
}

public sealed class UnlinkRepositoryCommandValidator : AbstractValidator<UnlinkRepositoryCommand>
{
    public UnlinkRepositoryCommandValidator()
    {
        RuleFor(x => x.WorkspaceId).NotEmpty();
        RuleFor(x => x.RepositoryId).NotEmpty();
    }
}
