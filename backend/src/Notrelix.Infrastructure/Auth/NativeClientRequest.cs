using Notrelix.Domain.Identity.Sessions;

namespace Notrelix.Infrastructure.Auth;

/// <summary>
/// Reads the headers a native (mobile or desktop) client sends to ask for token transport in the body instead of
/// cookies. The header only selects the transport; it never grants anything (a request that relies on
/// cookies is still CSRF-checked, see <c>CsrfApplicabilityClassifier</c>).
/// </summary>
public static class NativeClientRequest
{
    public const string ClientHeader = "X-Notrelix-Client";
    public const string DeviceHeader = "X-Notrelix-Device";
    public const int DeviceNameMaxLength = 64;

    /// <summary>The session client kind the header names (<c>mobile</c> or <c>desktop</c>), or null for a browser or an unknown value.</summary>
    public static string? Kind(HttpRequest request)
    {
        var value = request.Headers[ClientHeader].ToString().Trim();
        if (string.Equals(value, SessionClientKinds.Mobile, StringComparison.OrdinalIgnoreCase)) return SessionClientKinds.Mobile;
        if (string.Equals(value, SessionClientKinds.Desktop, StringComparison.OrdinalIgnoreCase)) return SessionClientKinds.Desktop;
        return null;
    }

    public static bool IsNative(HttpRequest request) => Kind(request) is not null;

    /// <summary>
    /// Set on the callback of a native flow, which the system browser (no header) completes: the session it issues
    /// belongs to the app that started the flow, not to the browser.
    /// </summary>
    public const string FlowKindItem = "Notrelix.NativeFlowKind";

    /// <summary>True when the request carries a browser session credential the browser would attach by itself.</summary>
    public static bool CarriesSessionCookie(HttpRequest request) =>
        request.Cookies.ContainsKey("accessToken") || request.Cookies.ContainsKey("refreshToken");

    /// <summary>
    /// Drops control and format characters (log and header injection), turns every whitespace run into one space and caps the
    /// length. Returns null when nothing printable is left.
    /// </summary>
    public static string? SanitizeDeviceName(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        var cleaned = new System.Text.StringBuilder(raw.Length);
        foreach (var ch in raw)
        {
            if (char.IsWhiteSpace(ch))
            {
                cleaned.Append(' ');
            }
            else if (!char.IsControl(ch) && char.GetUnicodeCategory(ch) != System.Globalization.UnicodeCategory.Format)
            {
                cleaned.Append(ch);
            }
        }

        var collapsed = string.Join(' ', cleaned.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries));
        if (collapsed.Length == 0)
        {
            return null;
        }

        if (collapsed.Length <= DeviceNameMaxLength)
        {
            return collapsed;
        }

        // Do not cut a surrogate pair in half.
        var length = char.IsHighSurrogate(collapsed[DeviceNameMaxLength - 1]) ? DeviceNameMaxLength - 1 : DeviceNameMaxLength;
        return collapsed[..length].TrimEnd();
    }
}
