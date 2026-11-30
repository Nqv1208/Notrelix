namespace Notrelix.Domain.Identity.Sessions;

/// <summary>The kinds of client a session can belong to. Web keeps cookies; mobile carries tokens in the body.</summary>
public static class SessionClientKinds
{
    public const string Web = "web";
    public const string Mobile = "mobile";
}
