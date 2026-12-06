using global::Notrelix.Application.Common.Models;
using Notrelix.Application.Common.Requests.Scoping;
using Notrelix.Application.Features.Documents.Abstractions;
using Notrelix.Application.Features.Documents.DTOs;
using Notrelix.Application.Features.Documents.Pages.Services;

namespace Notrelix.Application.Features.Documents.Pages.Queries.GetPublicPage;

/// <summary>
/// A page as an anonymous visitor reads it: its title, icon and the text-like blocks, in order. No page id, comment,
/// member, workspace name, cover, attachment, embed or child page is carried, and a text run keeps its marks but never
/// a person or page mention.
/// </summary>
public record PublicPageDto(string Title, string Icon, DateTime? UpdatedAt, IReadOnlyList<PageVersionBlockDto> Blocks);

public record GetPublicPageQuery(string LinkToken) : IQuery<Result<PublicPageDto>>, IReadRequest, IAnonymousRequest, IGlobalRequest;

public class GetPublicPageQueryHandler : IRequestHandler<GetPublicPageQuery, Result<PublicPageDto>>
{
    /// <summary>A page holds at most this many live blocks; the public read returns them whole.</summary>
    private const int MaxBlocks = 5000;

    private readonly PublicPageScope _scope;
    private readonly IDocumentDbContext _context;

    public GetPublicPageQueryHandler(PublicPageScope scope, IDocumentDbContext context)
    {
        _scope = scope;
        _context = context;
    }

    public async Task<Result<PublicPageDto>> Handle(GetPublicPageQuery request, CancellationToken ct)
    {
        // The token is a secret: it is never put in an exception, a log line or the answer.
        var page = await _scope.OpenAsync(request.LinkToken, ct)
            ?? throw new NotFoundException("Page", "public");

        var rows = await _context.Blocks.AsNoTracking()
            .Where(b => b.PageId == page.Id && b.DeletedAt == null)
            .Take(MaxBlocks)
            .ToListAsync(ct);
        var blocks = rows
            .Where(b => PublicPageContent.IsShown(b.Type))
            .OrderBy(b => b.Position.Value, StringComparer.Ordinal)
            .Select(b => new PageVersionBlockDto(
                b.Id, b.ParentId, b.Type.ToString(),
                PublicPageContent.Content(b.Content?.Data.Value),
                PublicPageContent.Properties(b.Properties?.Data.Value),
                b.Position.Value))
            .ToList();

        return Result<PublicPageDto>.Success(new PublicPageDto(page.Title, page.Icon, page.UpdatedAt?.UtcDateTime, blocks));
    }
}
