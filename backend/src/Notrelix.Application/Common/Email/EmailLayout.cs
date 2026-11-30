using System.Net;

namespace Notrelix.Application.Common.Email;

/// <summary>The absolute addresses a branded email needs; the logo is the PNG the web gateway serves at <see cref="LogoPath"/>.</summary>
public sealed record EmailBrand(string AppBaseUrl, string LogoUrl)
{
    public const string LogoPath = "/email/notrelix-mark.png";

    /// <summary>For a host without an app address: no logo image and no app link, the wordmark text still names the product.</summary>
    public static readonly EmailBrand None = new(string.Empty, string.Empty);

    public static EmailBrand FromAppBaseUrl(string appBaseUrl)
    {
        var baseUrl = appBaseUrl.TrimEnd('/');
        return new EmailBrand(baseUrl, baseUrl + LogoPath);
    }
}

/// <summary>The one shell of every Notrelix email: brand strip, logo header, the content blocks, and a footer outside the card.</summary>
public static class EmailLayout
{
    // 123x96 PNG of the mark shown at 32px tall.
    private const int LogoWidth = 41;
    private const int LogoHeight = 32;

    private const string Css =
        "body{margin:0;padding:0;-webkit-text-size-adjust:100%;-ms-text-size-adjust:100%}"
        + "table,td{mso-table-lspace:0;mso-table-rspace:0}"
        + "img{border:0;outline:none;text-decoration:none;-ms-interpolation-mode:bicubic}"
        + "@media only screen and (max-width:600px){.nx-pad{padding-left:24px !important;padding-right:24px !important}}";

    public const string DefaultFooterReason =
        "You received this email because it relates to your Notrelix account or an invitation sent to this address.";

    public static string Wrap(string contentHtml, EmailBrand brand, string? footerReason = null)
    {
        var preheader = string.Empty;
        if (contentHtml.StartsWith(EmailBlocks.PreheaderMarker, StringComparison.Ordinal))
        {
            var end = contentHtml.IndexOf("</div>", StringComparison.Ordinal) + "</div>".Length;
            preheader = contentHtml[..end];
            contentHtml = contentHtml[end..];
        }

        var font = EmailBlocks.FontStack;
        var appLink = EmailBlocks.IsSafeUrl(brand.AppBaseUrl)
            ? $"<a href=\"{WebUtility.HtmlEncode(brand.AppBaseUrl)}\" target=\"_blank\" style=\"color:{EmailBlocks.AccentInk};text-decoration:underline\">{WebUtility.HtmlEncode(brand.AppBaseUrl)}</a><br />"
            : string.Empty;

        var hasLogo = !string.IsNullOrWhiteSpace(brand.LogoUrl);
        var logo = hasLogo
            ? $"<td valign=\"middle\"><img src=\"{WebUtility.HtmlEncode(brand.LogoUrl)}\" width=\"{LogoWidth}\" height=\"{LogoHeight}\" alt=\"Notrelix\" style=\"display:block;border:0;width:{LogoWidth}px;height:{LogoHeight}px\" /></td>"
            : string.Empty;
        var logoGap = hasLogo ? "padding-left:10px" : "padding-left:0";

        return $"""
            <!DOCTYPE html>
            <html lang="en" xmlns:v="urn:schemas-microsoft-com:vml" xmlns:o="urn:schemas-microsoft-com:office:office">
            <head>
            <meta charset="utf-8" />
            <meta name="viewport" content="width=device-width, initial-scale=1" />
            <meta http-equiv="X-UA-Compatible" content="IE=edge" />
            <meta name="x-apple-disable-message-reformatting" />
            <meta name="color-scheme" content="light" />
            <meta name="supported-color-schemes" content="light" />
            <title>Notrelix</title>
            <!--[if mso]><noscript><xml><o:OfficeDocumentSettings><o:PixelsPerInch>96</o:PixelsPerInch></o:OfficeDocumentSettings></xml></noscript><![endif]-->
            <style>{Css}</style>
            </head>
            <body style="margin:0;padding:0;background-color:{EmailBlocks.Canvas};font-family:{font}">
            {preheader}
            <table role="presentation" width="100%" border="0" cellpadding="0" cellspacing="0" bgcolor="{EmailBlocks.Canvas}" style="background-color:{EmailBlocks.Canvas}">
            <tr><td align="center" style="padding:32px 16px 40px">
            <!--[if mso]><table role="presentation" width="600" align="center" border="0" cellpadding="0" cellspacing="0"><tr><td><![endif]-->
            <table role="presentation" width="100%" border="0" cellpadding="0" cellspacing="0" style="max-width:600px;width:100%">
            <tr><td>
            <table role="presentation" width="100%" border="0" cellpadding="0" cellspacing="0" bgcolor="{EmailBlocks.Card}" style="background-color:{EmailBlocks.Card};border:1px solid {EmailBlocks.Line};border-radius:12px;overflow:hidden">
            <tr><td height="4" bgcolor="{EmailBlocks.Accent}" style="height:4px;line-height:4px;font-size:0;background-color:{EmailBlocks.Accent};background-image:linear-gradient(135deg,#ff1e56 0%,#fc744c 35%,#1e90ff 100%)">&nbsp;</td></tr>
            <tr><td class="nx-pad" style="padding:32px 40px 0">
            <table role="presentation" border="0" cellpadding="0" cellspacing="0"><tr>
            {logo}
            <td valign="middle" style="{logoGap};font-family:{font};font-size:18px;line-height:32px;font-weight:600;letter-spacing:-0.2px;color:{EmailBlocks.TextStrong}">Notrelix</td>
            </tr></table>
            </td></tr>
            <tr><td class="nx-pad" style="padding:28px 40px 40px">
            {contentHtml}
            </td></tr>
            </table>
            </td></tr>
            <tr><td align="center" style="padding:24px 16px 0;font-family:{font};font-size:12px;line-height:18px;color:{EmailBlocks.TextMuted}">
            {WebUtility.HtmlEncode(footerReason ?? DefaultFooterReason)}<br />
            {appLink}&copy; {DateTime.UtcNow.Year} Notrelix
            </td></tr>
            </table>
            <!--[if mso]></td></tr></table><![endif]-->
            </td></tr>
            </table>
            </body>
            </html>
            """;
    }
}
