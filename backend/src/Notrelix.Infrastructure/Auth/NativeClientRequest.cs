namespace Notrelix.Infrastructure.Auth;

/// <summary>
/// Reads the headers a native (mobile) client sends to ask for token transport in the body instead of
/// cookies. The header only selects the transport; it never grants anything (a request that relies on
/// cookies is still CSRF-checked, see <c>CsrfApplicabilityClassifier</c>).
/// </summary>
public static class NativeClientRequest
{
    public const string ClientHeader = "X-Notrelix-Client";
    public const string DeviceHeader = "X-Notrelix-Device";
    public const string MobileValue = "mobile";
    public const int DeviceNameMaxLength = 64;

    public static bool IsMobile(HttpRequest request) =>
        string.Equals(request.Headers[ClientHeader].ToString().Trim(), MobileValue, StringComparison.OrdinalIgnoreCase);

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
