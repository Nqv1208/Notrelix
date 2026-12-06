
namespace Notrelix.Application.Features.Governance.ShareLinks.Commands.CreateShareLink;

public sealed class CreateShareLinkCommandValidator : AbstractValidator<CreateShareLinkCommand>
{
    public CreateShareLinkCommandValidator()
    {
        RuleFor(x => x.ResourceKind)
            .Must(kind => ResourceKind.TryCreate(kind, out _))
            .WithMessage("'ResourceKind' must be a canonical resource kind (context.resource), e.g. 'work-management.board'.");

        // A share link grants Viewer or Commenter only, never Editor or above (Lead decision L5).
        RuleFor(x => x.Level)
            .Must(level => Enum.TryParse<PermissionLevel>(level, true, out var parsed) &&
                           parsed is PermissionLevel.Viewer or PermissionLevel.Commenter)
            .WithMessage("'Level' must be 'Viewer' or 'Commenter'. A share link never grants Editor or above.");

        // Opening a link to someone with no sign-in is allowed for a page only, and read-only (owner decision 2026-12-06).
        RuleFor(x => x.AccessMode)
            .Must(mode => string.Equals(mode, ShareLinkResources.WorkspaceOnlyMode, StringComparison.OrdinalIgnoreCase) || ShareLinkResources.IsPublic(mode))
            .WithMessage("'AccessMode' must be 'WorkspaceOnly' or 'Public'.");
        RuleFor(x => x)
            .Must(x => string.Equals(x.ResourceKind, ShareLinkResources.PageKind, StringComparison.Ordinal))
            .When(x => ShareLinkResources.IsPublic(x.AccessMode))
            .WithMessage("A public link can be made for a page only.");
        RuleFor(x => x.Level)
            .Must(level => string.Equals(level, nameof(PermissionLevel.Viewer), StringComparison.OrdinalIgnoreCase))
            .When(x => ShareLinkResources.IsPublic(x.AccessMode))
            .WithMessage("A public link is read-only: 'Level' must be 'Viewer'.");

        // Creation requires an expiry (Lead decision L5); the workspace maximum is an owner question.
        RuleFor(x => x.ExpiresAt)
            .NotNull()
            .WithMessage("'ExpiresAt' is required: a share link needs an expiry.");
    }
}
