namespace Notrelix.Application.Features.Integrations.Repositories.Commands.SetRepositorySync;

public sealed class SetRepositorySyncCommandValidator : AbstractValidator<SetRepositorySyncCommand>
{
    public SetRepositorySyncCommandValidator()
    {
        RuleFor(x => x.WorkspaceId).NotEmpty();
        RuleFor(x => x.RepositoryId).NotEmpty();
    }
}
