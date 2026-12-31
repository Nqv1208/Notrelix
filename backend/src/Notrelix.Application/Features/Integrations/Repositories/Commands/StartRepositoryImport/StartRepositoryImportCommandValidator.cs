namespace Notrelix.Application.Features.Integrations.Repositories.Commands.StartRepositoryImport;

public sealed class StartRepositoryImportCommandValidator : AbstractValidator<StartRepositoryImportCommand>
{
    public StartRepositoryImportCommandValidator()
    {
        RuleFor(x => x.WorkspaceId).NotEmpty();
        RuleFor(x => x.RepositoryId).NotEmpty();
    }
}
