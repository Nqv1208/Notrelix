namespace Notrelix.Domain.Documents.Pages;

/// <summary>
/// Which writer path owns a page right now. A page is classic (REST block writes with an expected version) or live
/// (a shared CRDT document behind the collab server), never both. New pages are classic.
/// </summary>
public enum PageEditMode
{
    Classic = 0,
    Live = 1
}
