namespace Notrelix.Domain.Identity.Sessions;

/// <summary>The kinds of client a session can belong to. Web keeps cookies; mobile and desktop carry tokens in the body.</summary>
public static class SessionClientKinds
{
    public const string Web = "web";
    public const string Mobile = "mobile";
    public const string Desktop = "desktop";
}
