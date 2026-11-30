using System.Net;
using System.Text;

namespace Notrelix.Application.Common.Email;

public enum EmailTone
{
    Info,
    Warning,
    Danger,
}

/// <summary>
/// The building blocks of every Notrelix email body. Each helper returns an inline-styled, email-safe HTML fragment (tables, no
/// flex/grid, no CSS variables) with every inserted value HTML-encoded; <c>EmailLayout.Wrap</c> puts the fragments in the shared shell.
/// The colours are the brand tokens of frontend/packages/ui/tokens/src/css/index.css converted to hex (see DESIGN.md, "Email").
/// Members ending in <c>Html</c> take markup that the caller has already made safe (built from <see cref="Strong"/>, <see cref="Link"/>, <see cref="Encode"/>).
/// </summary>
public static class EmailBlocks
{
    // --accent-tone-light-solid, its ink, and --accent subtle.
    internal const string Accent = "#1666cc";
    internal const string AccentInk = "#0f56ae";
    internal const string AccentSubtle = "#e7f0fc";

    internal const string Canvas = "#f7f8fa";
    internal const string Card = "#ffffff";
    internal const string Line = "#e1e5ea";
    internal const string Panel = "#eff1f4";
    internal const string TextStrong = "#161a21";
    internal const string TextMuted = "#4f5866";

    internal const string Danger = "#c42340";
    internal const string DangerSubtle = "#fdecef";
    internal const string Warning = "#8a5a00";
    internal const string WarningSubtle = "#fff4d6";

    internal const string FontStack = "'Be Vietnam Pro',-apple-system,'Segoe UI',Roboto,Helvetica,Arial,sans-serif";
    internal const string MonoStack = "'IBM Plex Mono',SFMono-Regular,Menlo,Consolas,monospace";

    internal const string PreheaderMarker = "<div data-nx=\"preheader\"";

    public static string Encode(string? value) => WebUtility.HtmlEncode(value ?? string.Empty);

    /// <summary>Only absolute http(s) URLs may become a link.</summary>
    public static bool IsSafeUrl(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https";

    public static string Strong(string text) => $"<strong style=\"font-weight:600;color:{TextStrong}\">{Encode(text)}</strong>";

    /// <summary>An inline link, or just the encoded text when the URL is not http(s).</summary>
    public static string Link(string text, string url) => IsSafeUrl(url)
        ? $"<a href=\"{Encode(url)}\" target=\"_blank\" style=\"color:{AccentInk};text-decoration:underline\">{Encode(text)}</a>"
        : Encode(text);

    /// <summary>Hidden inbox preview text; the layout moves it above the card.</summary>
    public static string Preheader(string text) =>
        $"{PreheaderMarker} style=\"display:none;font-size:1px;line-height:1px;max-height:0;max-width:0;opacity:0;overflow:hidden;mso-hide:all\">"
        + Encode(text) + string.Concat(Enumerable.Repeat("&#8204;&nbsp;", 40)) + "</div>";

    public static string Heading(string text) =>
        $"<h1 style=\"margin:0 0 16px;font-family:{FontStack};font-size:22px;line-height:30px;font-weight:600;color:{TextStrong}\">{Encode(text)}</h1>";

    public static string Paragraph(string text) => ParagraphHtml(Encode(text));

    public static string ParagraphHtml(string safeHtml) =>
        $"<p style=\"margin:0 0 16px;font-family:{FontStack};font-size:15px;line-height:24px;color:{TextMuted}\">{safeHtml}</p>";

    public static string SmallPrint(string text) => SmallPrintHtml(Encode(text));

    public static string SmallPrintHtml(string safeHtml) =>
        $"<p style=\"margin:0 0 8px;font-family:{FontStack};font-size:13px;line-height:20px;color:{TextMuted}\">{safeHtml}</p>";

    /// <summary>A bulletproof button plus a "paste this link" line; without an http(s) URL only the label is written.</summary>
    public static string Button(string label, string url)
    {
        if (!IsSafeUrl(url))
            return Paragraph(label);

        var safeUrl = Encode(url);
        return $"""
            <table role="presentation" border="0" cellpadding="0" cellspacing="0" style="margin:8px 0 16px"><tr><td align="center" bgcolor="{Accent}" style="border-radius:8px;background-color:{Accent}"><a href="{safeUrl}" target="_blank" style="display:inline-block;padding:12px 24px;font-family:{FontStack};font-size:15px;line-height:24px;font-weight:600;color:#ffffff;text-decoration:none;border-radius:8px">{Encode(label)}</a></td></tr></table>
            <p style="margin:0 0 16px;font-family:{FontStack};font-size:12px;line-height:18px;color:{TextMuted}">Or paste this link into your browser:<br /><a href="{safeUrl}" target="_blank" style="color:{AccentInk};word-break:break-all">{safeUrl}</a></p>
            """;
    }

    /// <summary>A one-time code in a soft panel.</summary>
    public static string Code(string code) =>
        $"<table role=\"presentation\" width=\"100%\" border=\"0\" cellpadding=\"0\" cellspacing=\"0\" style=\"margin:8px 0 24px\"><tr><td align=\"center\" bgcolor=\"{Panel}\" style=\"background-color:{Panel};border-radius:8px;padding:20px\"><span style=\"font-family:{MonoStack};font-size:32px;line-height:40px;font-weight:600;letter-spacing:8px;color:{TextStrong}\">{Encode(code)}</span></td></tr></table>";

    /// <summary>A label/value table, e.g. When and Device of a security notice.</summary>
    public static string Facts(IEnumerable<(string Label, string Value)> rows)
    {
        var html = new StringBuilder(
            "<table role=\"presentation\" width=\"100%\" border=\"0\" cellpadding=\"0\" cellspacing=\"0\" style=\"margin:0 0 24px;border-top:1px solid " + Line + "\">");
        foreach (var (label, value) in rows)
        {
            html.Append("<tr><td width=\"96\" valign=\"top\" style=\"padding:10px 12px 10px 0;border-bottom:1px solid ").Append(Line)
                .Append(";font-family:").Append(FontStack).Append(";font-size:13px;line-height:20px;color:").Append(TextMuted).Append("\">")
                .Append(Encode(label)).Append("</td><td valign=\"top\" style=\"padding:10px 0;border-bottom:1px solid ").Append(Line)
                .Append(";font-family:").Append(FontStack).Append(";font-size:14px;line-height:20px;font-weight:600;color:").Append(TextStrong)
                .Append(";word-break:break-word\">").Append(Encode(value)).Append("</td></tr>");
        }

        return html.Append("</table>").ToString();
    }

    public static string Callout(string text, EmailTone tone = EmailTone.Info)
    {
        var (ink, background) = tone switch
        {
            EmailTone.Danger => (Danger, DangerSubtle),
            EmailTone.Warning => (Warning, WarningSubtle),
            _ => (AccentInk, AccentSubtle),
        };
        return $"<table role=\"presentation\" width=\"100%\" border=\"0\" cellpadding=\"0\" cellspacing=\"0\" style=\"margin:0 0 16px\"><tr><td bgcolor=\"{background}\" style=\"background-color:{background};border-left:3px solid {ink};border-radius:8px;padding:12px 16px;font-family:{FontStack};font-size:14px;line-height:22px;color:{ink}\">{Encode(text)}</td></tr></table>";
    }

    /// <summary>One entry of a list (a digest line): bold title, a muted note, an excerpt and an optional link.</summary>
    public static string Item(string title, string note, string body, string? linkLabel = null, string? linkUrl = null)
    {
        var link = linkLabel is not null && linkUrl is not null ? " " + Link(linkLabel, linkUrl) : string.Empty;
        return $"<table role=\"presentation\" width=\"100%\" border=\"0\" cellpadding=\"0\" cellspacing=\"0\" style=\"margin:0 0 12px\"><tr><td style=\"border:1px solid {Line};border-radius:8px;padding:12px 16px;font-family:{FontStack};font-size:14px;line-height:22px;color:{TextMuted}\">{Strong(title)} <span style=\"font-size:13px\">({Encode(note)})</span><br />{Encode(body)}{link}</td></tr></table>";
    }

    public static string Divider() =>
        $"<div style=\"height:1px;line-height:1px;font-size:1px;background-color:{Line};margin:24px 0\">&nbsp;</div>";
}
