
namespace Notrelix.Application.Features.Collaboration.Comments.Commands.CreateComment;

public class CreateCommentCommandValidator : AbstractValidator<CreateCommentCommand>
{
    public const int MaxMentionedTeams = 10;

    public CreateCommentCommandValidator()
    {
        RuleFor(x => x.ResourceId).NotEmpty();
        RuleFor(x => x.ContentMd).NotEmpty().MaximumLength(Comment.MaxContentLength);
        // UC-COL-B04: a few Teams per comment, each a real id.
        RuleFor(x => x.MentionedTeamIds).Must(ids => ids is null || ids.Count <= MaxMentionedTeams)
            .WithMessage($"A comment mentions at most {MaxMentionedTeams} teams.");
        RuleForEach(x => x.MentionedTeamIds).NotEmpty();
    }
}
