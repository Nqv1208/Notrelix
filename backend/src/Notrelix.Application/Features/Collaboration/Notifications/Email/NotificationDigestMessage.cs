using System.Globalization;
using System.Net;
using System.Text;

namespace Notrelix.Application.Features.Collaboration.Notifications.Email;

/// <summary>One line of the daily digest: the sentence of a notification and what it is about.</summary>
public sealed record NotificationDigestLine(string Headline, NotificationEmailTarget? Target);

/// <summary>What one daily digest says: the Workspace, the first lines, how many there are in all, and where the buttons go.</summary>
public sealed record NotificationDigestContent(
    string WorkspaceName,
    IReadOnlyList<NotificationDigestLine> Lines,
    int Total,
    string InboxUrl,
    string SettingsUrl);

/// <summary>
/// Renders the daily digest email (UC-COL-D14, artboard Col-Email-Digest): the Workspace, how many notifications the person has not read in
/// the last 24 hours, the first lines (the sentence and the Item, Doc or Board), "and N more", one button that opens the Inbox, and a footer
/// that names the preference and links to the notification settings. Plain text and HTML (everything encoded), vi or en.
/// </summary>
public static class NotificationDigestMessage
{
    public static NotificationEmail Render(string? locale, NotificationDigestContent content)
    {
        var vi = NotificationEmailMessage.IsVietnamese(locale);
        var on = NotificationEmailMessage.OnWord(locale);
        var count = content.Total.ToString(CultureInfo.InvariantCulture);
        var heading = vi ? $"{count} thông báo bạn chưa đọc" : content.Total == 1 ? "1 notification you have not read" : $"{count} notifications you have not read";
        var label = vi ? "Tóm tắt hằng ngày" : "Daily digest";
        var lead = vi ? "Trong 24 giờ qua." : "In the last 24 hours.";
        var rest = content.Total - content.Lines.Count;
        var more = rest <= 0 ? null : vi ? $"và {rest} thông báo khác" : rest == 1 ? "and 1 more" : $"and {rest} more";
        var open = vi ? "Mở Hộp thư" : "Open Inbox";
        var becauseLead = vi ? "Bạn nhận email này vì đã bật email cho" : "You get this email because email is on for";
        var changeIn = vi ? "Đổi trong" : "Change it in";
        var settings = vi ? "Cài đặt thông báo" : "Notification settings";
        var subject = NotificationEmailMessage.Shorten($"{label} · {heading}", NotificationEmailMessage.MaxSubjectLength);

        static string TargetText(NotificationEmailTarget target) =>
            string.Join(' ', new[] { target.Key, target.Title }.Where(p => !string.IsNullOrWhiteSpace(p)));

        var text = new StringBuilder();
        text.AppendLine(content.WorkspaceName).AppendLine().AppendLine(heading).AppendLine(lead).AppendLine();
        foreach (var line in content.Lines)
        {
            text.Append("- ").AppendLine(line.Headline);
            if (line.Target is not null)
                text.Append("  ").Append(on).Append(' ').AppendLine(TargetText(line.Target));
        }

        if (more is not null)
            text.AppendLine().AppendLine(more);
        text.AppendLine().Append(open).Append(": ").AppendLine(content.InboxUrl);
        text.AppendLine().Append(becauseLead).Append(' ').Append(label).AppendLine(".")
            .Append(changeIn).Append(' ').Append(settings).Append(": ").AppendLine(content.SettingsUrl);

        static string E(string value) => WebUtility.HtmlEncode(value);
        var html = new StringBuilder();
        html.Append("<!DOCTYPE html><html><head><meta charset=\"utf-8\" /><meta name=\"viewport\" content=\"width=device-width, initial-scale=1\" /></head>")
            .Append("<body style=\"margin:0;padding:0;background:#F7F8FA;font-family:-apple-system,BlinkMacSystemFont,'Segoe UI',Roboto,sans-serif;color:#161A21\">")
            .Append("<table width=\"100%\" cellpadding=\"0\" cellspacing=\"0\" style=\"padding:24px 16px\"><tr><td align=\"center\">")
            .Append("<table width=\"560\" cellpadding=\"0\" cellspacing=\"0\" style=\"max-width:560px;width:100%;background:#FFFFFF;border:1px solid #E6E9EE;border-radius:12px\">")
            .Append("<tr><td style=\"padding:20px 32px 0;font-size:15px;font-weight:700;color:#1666CC\">Notrelix</td></tr>")
            .Append("<tr><td style=\"padding:20px 32px 28px\">")
            .Append("<p style=\"margin:0 0 6px;font-size:12px;color:#5F6875\">").Append(E(content.WorkspaceName)).Append("</p>")
            .Append("<p style=\"margin:0 0 4px;font-size:18px;font-weight:600;line-height:1.35\">").Append(E(heading)).Append("</p>")
            .Append("<p style=\"margin:0 0 18px;font-size:13px;color:#5F6875\">").Append(E(lead)).Append("</p>")
            .Append("<div style=\"margin:0 0 20px;border-top:1px solid #E6E9EE\">");
        foreach (var line in content.Lines)
        {
            html.Append("<div style=\"padding:11px 0;border-bottom:1px solid #E6E9EE\">")
                .Append("<p style=\"margin:0;font-size:14px;font-weight:500\">").Append(E(line.Headline)).Append("</p>");
            if (line.Target is not null)
            {
                html.Append("<p style=\"margin:2px 0 0;font-size:13px;color:#5F6875\">").Append(E(on)).Append(' ');
                if (!string.IsNullOrWhiteSpace(line.Target.Key))
                    html.Append("<span style=\"font-family:'IBM Plex Mono',ui-monospace,monospace;font-size:12px\">").Append(E(line.Target.Key)).Append("</span> ");
                html.Append(E(line.Target.Title)).Append("</p>");
            }

            html.Append("</div>");
        }

        html.Append("</div>");
        if (more is not null)
            html.Append("<p style=\"margin:0 0 22px;font-size:13px;color:#5F6875\">").Append(E(more)).Append("</p>");
        html.Append("<a href=\"").Append(E(content.InboxUrl))
            .Append("\" style=\"display:inline-block;background:#1666CC;color:#FFFFFF;font-weight:600;font-size:14px;padding:10px 18px;border-radius:8px;text-decoration:none\">")
            .Append(E(open)).Append("</a></td></tr>")
            .Append("<tr><td style=\"padding:16px 32px 20px;border-top:1px solid #E6E9EE;font-size:12px;color:#5F6875;line-height:1.55\">")
            .Append(E(becauseLead)).Append(" <b>").Append(E(label)).Append("</b>. ")
            .Append(E(changeIn)).Append(" <a href=\"").Append(E(content.SettingsUrl)).Append("\" style=\"color:#0F56AE;text-decoration:underline\">")
            .Append(E(settings)).Append("</a>.<br>Notrelix · ").Append(E(content.WorkspaceName)).Append("</td></tr>")
            .Append("</table></td></tr></table></body></html>");

        return new NotificationEmail(subject, html.ToString(), text.ToString());
    }
}
