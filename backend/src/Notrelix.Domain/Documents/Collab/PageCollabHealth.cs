namespace Notrelix.Domain.Documents.Collab;

/// <summary>Whether the shared document of a live page can be trusted. Only <c>Ok</c> serves clients.</summary>
public enum PageCollabHealth
{
    Ok = 0,
    ProjectionFailed = 1,
    Oversize = 2,
    Frozen = 3
}
