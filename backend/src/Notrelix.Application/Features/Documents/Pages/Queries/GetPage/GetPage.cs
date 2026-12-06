using global::Notrelix.Application.Common.Models;
using global::Notrelix.Application.Features.Documents.Common;
using global::Notrelix.Application.Features.Documents.DTOs;
using Notrelix.Application.Features.Documents.Abstractions;
using Notrelix.Application.Features.Governance.Public.Visibility;

namespace Notrelix.Application.Features.Documents.Pages.Queries.GetPage;

public record GetPageQuery(Guid PageId) : IQuery<Result<PageDto>>, IAuthenticatedRequest, IReadRequest, IResourceScopedRequest, IRequirePermission
{
    public PermissionAction Action => PermissionAction.ViewPage;
    public ResourceRef Resource => ResourceRef.Create(ResourceKind.Create("documents.page"), PageId);
}

public class GetPageQueryHandler : IRequestHandler<GetPageQuery, Result<PageDto>>
{
    private readonly IDocumentDbContext _context;
    private readonly IResourceVisibility _visibility;
    private readonly ICurrentRequestContext _requestContext;
    private readonly Pages.Services.IPageEditAccess _editAccess;

    public GetPageQueryHandler(IDocumentDbContext context, IResourceVisibility visibility, ICurrentRequestContext requestContext, Pages.Services.IPageEditAccess editAccess)
    {
        _editAccess = editAccess;
        _context = context;
        _visibility = visibility;
        _requestContext = requestContext;
    }

    public async Task<Result<PageDto>> Handle(GetPageQuery request, CancellationToken ct)
    {
        var page = await _context.Pages.AsNoTracking()
            .FirstOrDefaultAsync(page => page.Id == request.PageId && page.DeletedAt == null, ct);
        if (page is null) throw new NotFoundException(nameof(Page), request.PageId);

        IReadOnlyCollection<Guid> spaces = page.SpaceId is null
            ? []
            : await _visibility.VisibleSpaceIdsAsync(page.WorkspaceId, _requestContext.UserId, ct);
        // A trashed page takes no write whatever the caller's level (Documents_Page_CannotEditArchived).
        var trashed = page.Status == Notrelix.Domain.Documents.Pages.PageStatus.Archived;
        var canEdit = !trashed && await _editAccess.CanEditAsync(page.Id, ct);
        bool? canRestore = trashed ? await _editAccess.CanRestoreAsync(page.Id, ct) : null;
        return Result<PageDto>.Success(DocumentDtoMapper.ToPageDto(page, spaces) with { CanEdit = canEdit, CanRestore = canRestore, EditMode = page.EditMode == PageEditMode.Live ? "live" : "classic" });
    }
}
