namespace Notrelix.Application.Features.Integrations.Repositories.Commands.LinkRepository;

public sealed class LinkRepositoryCommandValidator : AbstractValidator<LinkRepositoryCommand>
{
    public LinkRepositoryCommandValidator()
    {
        RuleFor(x => x.WorkspaceId).NotEmpty();
        RuleFor(x => x.ConnectionId).NotEmpty();
        RuleFor(x => x.Repository).NotEmpty().MaximumLength(RepositoryLink.MaxRepositoryLength);
    }
}
