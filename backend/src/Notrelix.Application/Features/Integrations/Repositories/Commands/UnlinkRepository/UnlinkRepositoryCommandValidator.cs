namespace Notrelix.Application.Features.Integrations.Repositories.Commands.UnlinkRepository;

public sealed class UnlinkRepositoryCommandValidator : AbstractValidator<UnlinkRepositoryCommand>
{
    public UnlinkRepositoryCommandValidator()
    {
        RuleFor(x => x.WorkspaceId).NotEmpty();
        RuleFor(x => x.RepositoryId).NotEmpty();
    }
}
