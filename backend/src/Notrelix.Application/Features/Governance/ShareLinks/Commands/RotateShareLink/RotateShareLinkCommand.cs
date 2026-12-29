using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Governance.Abstractions;
using Notrelix.Application.Features.Governance.DTOs;
using Notrelix.Application.Features.Governance.ShareLinks.Commands.CreateShareLink;

namespace Notrelix.Application.Features.Governance.ShareLinks.Commands.RotateShareLink;

/// <summary>
/// Replaces the token of a link that still opens its resource: the old token stops working at once (it now answers
/// the same 404 as an unknown one), a new one is returned once and never again. It is authorized on the shared
/// resource named by the route, with the action that creating or turning off a link there needs, so the people who
/// may rotate a link are the people who may make or turn off one (a Board or Page manager, and the workspace Owner
/// and Admin through the baseline). The expiry does not move: rotating never lengthens a link.
/// </summary>
public record RotateShareLinkCommand(
    string ResourceKind,
    Guid ResourceId,
    Guid ShareLinkId) : ICommand<Result<CreateShareLinkResponse>>, IAuthenticatedRequest, IResourceScopedRequest, IRequirePermission, IWriteRequest
{
    internal ResourceKind Kind => ShareLinkResources.ParseKind(ResourceKind);

    PermissionAction IRequirePermission.Action => ShareLinkResources.ActionFor(Kind);
    ResourceRef IResourceScopedRequest.Resource => ResourceRef.Create(Kind, ResourceId);
    ResourceRef IRequirePermission.Resource => ResourceRef.Create(Kind, ResourceId);
}

public class RotateShareLinkCommandHandler : IRequestHandler<RotateShareLinkCommand, Result<CreateShareLinkResponse>>
{
    private readonly IGovernanceDbContext _context;
    private readonly ICurrentUser _currentUser;
    private readonly IDateTimeProvider _dateTimeProvider;
    private readonly IAuditService _auditService;

    public RotateShareLinkCommandHandler(
        IGovernanceDbContext context,
        ICurrentUser currentUser,
        IDateTimeProvider dateTimeProvider,
        IAuditService auditService)
    {
        _context = context;
        _currentUser = currentUser;
        _dateTimeProvider = dateTimeProvider;
        _auditService = auditService;
    }

    public async Task<Result<CreateShareLinkResponse>> Handle(
        RotateShareLinkCommand request,
        CancellationToken cancellationToken)
    {
        var shareLink = await _context.ShareLinks
            .FirstOrDefaultAsync(s => s.Id == request.ShareLinkId, cancellationToken);
        var now = _dateTimeProvider.UtcNow;

        // A link of another resource, one turned off or past its expiry (the list never shows it, and rotating
        // would bring it back to life) and one that does not exist all answer the same NotFound.
        if (shareLink == null
            || shareLink.ResourceKind != request.Kind
            || shareLink.ResourceId != request.ResourceId
            || shareLink.IsExpired(now))
        {
            throw new NotFoundException(nameof(ShareLink), request.ShareLinkId);
        }

        var userId = _currentUser.UserId;

        // Same recipe as a new link: 256 random bits, lowercase hex, kept only as its digest.
        var rawToken = Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
        shareLink.RotateTokenHash(ShareLinkTokenHash.Create(rawToken), userId, now);

        // The audit row names the link, never a token or a digest.
        await _auditService.RecordAsync(
            shareLink.WorkspaceId,
            userId,
            "RotateShareLink",
            ResourceRef.Create(request.Kind, request.ResourceId),
            AuditMetadata.Create(),
            AuditSeverity.Info,
            cancellationToken: cancellationToken,
            change: new AuditChange(
                null,
                null,
                new { linkId = shareLink.Id, tokenRotated = false },
                new { linkId = shareLink.Id, tokenRotated = true }));

        var dto = new ShareLinkDto(
            shareLink.Id,
            shareLink.WorkspaceId,
            shareLink.ResourceKind.ToString(),
            shareLink.ResourceId,
            shareLink.AccessMode.ToString(),
            shareLink.Level.ToString(),
            true,
            shareLink.ExpiresAt);

        return Result<CreateShareLinkResponse>.Success(new CreateShareLinkResponse(dto, rawToken));
    }
}
