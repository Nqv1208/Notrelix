using Notrelix.Application.Features.Documents.Collab.Services;

namespace Notrelix.Application.Tests.Features.Documents;

/// <summary>A classic page is never looked up in the live-editing store, so these handlers need none of it.</summary>
internal static class ClassicPagesOnly
{
    public static readonly LivePageRows Rows = new(null!, null!, null!, null!);
}
