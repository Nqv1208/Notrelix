using System.Globalization;
using System.Net;
using System.Text;
using Notrelix.Domain.Collaboration.Preferences;

namespace Notrelix.Application.Features.Collaboration.Notifications.Email;

/// <summary>What one notification is about: an Item (with its key), a Doc or a Board, by name.</summary>
public sealed record NotificationEmailTarget(string? Key, string Title);

/// <summary>Everything the email of one notification shows (UC-COL-D13).</summary>
public sealed record NotificationEmailContent(
    string ProducedType,
    string? ActorName,
    string WorkspaceName,
    NotificationEmailTarget? Target,
    string? Excerpt,
    string OpenUrl,
    string SettingsUrl);

/// <summary>The words of one notification email.</summary>
public sealed record NotificationEmail(string Subject, string BodyHtml, string BodyText);

/// <summary>
/// Renders the email of one notification (UC-COL-D13, artboard Col-Email-Notification): the Workspace, one sentence that says who did
/// what, the Item, Doc or Board it is about, the excerpt the notification carries, one button that opens it, and a footer that names the
/// preference the person turned on and links to the notification settings. Plain text and HTML (everything encoded), in the person's language
/// (vi or en; any other language reads English). Chat notifications are not rendered: they have their own digest (UC-CHT-H09).
/// <see cref="Render"/> returns null for any type it does not describe.
/// </summary>
public static class NotificationEmailMessage
{
    public static NotificationEmail? Render(string? locale, NotificationEmailContent content)
    {
        var preferenceType = NotificationTypes.FromProducedType(content.ProducedType);
        if (preferenceType is null)
            return null;

        var words = IsVietnamese(locale) ? Vi : En;
        if (!words.Sentences.TryGetValue(content.ProducedType, out var sentence)
            || !words.TypeLabels.TryGetValue(preferenceType, out var typeLabel))
            return null;

        var actor = string.IsNullOrWhiteSpace(content.ActorName) ? words.Someone : content.ActorName.Trim();
        var headline = sentence.Replace("{actor}", actor, StringComparison.Ordinal);
        var targetText = content.Target is null
            ? null
            : string.Join(' ', new[] { content.Target.Key, content.Target.Title }.Where(p => !string.IsNullOrWhiteSpace(p)));
        var subject = Shorten(string.IsNullOrEmpty(targetText) ? headline : $"{headline} · {targetText}", MaxSubjectLength);
        var excerpt = NotificationExcerpt.From(content.Excerpt);
        var because = string.Format(CultureInfo.InvariantCulture, words.Because, typeLabel);

        var text = new StringBuilder();
        text.AppendLine(content.WorkspaceName).AppendLine().AppendLine(headline);
        if (!string.IsNullOrEmpty(targetText))
            text.Append(words.On).Append(' ').AppendLine(targetText);
        if (excerpt is not null)
            text.AppendLine().Append("> ").AppendLine(excerpt);
        text.AppendLine().Append(words.Open).Append(": ").AppendLine(content.OpenUrl);
        text.AppendLine().AppendLine(because).Append(words.ChangeIn).Append(' ').Append(words.Settings).Append(": ").AppendLine(content.SettingsUrl);

        static string E(string value) => WebUtility.HtmlEncode(value);
        var html = new StringBuilder();
        html.Append("<!DOCTYPE html><html><head><meta charset=\"utf-8\" /><meta name=\"viewport\" content=\"width=device-width, initial-scale=1\" /></head>")
            .Append("<body style=\"margin:0;padding:0;background:#F7F8FA;font-family:-apple-system,BlinkMacSystemFont,'Segoe UI',Roboto,sans-serif;color:#161A21\">")
            .Append("<table width=\"100%\" cellpadding=\"0\" cellspacing=\"0\" style=\"padding:24px 16px\"><tr><td align=\"center\">")
            .Append("<table width=\"560\" cellpadding=\"0\" cellspacing=\"0\" style=\"max-width:560px;width:100%;background:#FFFFFF;border:1px solid #E6E9EE;border-radius:12px\">")
            .Append("<tr><td style=\"padding:20px 32px 0;font-size:15px;font-weight:700;color:#1666CC\">Notrelix</td></tr>")
            .Append("<tr><td style=\"padding:20px 32px 28px\">")
            .Append("<p style=\"margin:0 0 6px;font-size:12px;color:#5F6875\">").Append(E(content.WorkspaceName)).Append("</p>")
            .Append("<p style=\"margin:0 0 4px;font-size:18px;font-weight:600;line-height:1.35\">").Append(E(headline)).Append("</p>")
            .Append("<p style=\"margin:0 0 18px;font-size:13px;color:#5F6875\">");
        if (content.Target is not null)
        {
            html.Append(E(words.On)).Append(' ');
            if (!string.IsNullOrWhiteSpace(content.Target.Key))
                html.Append("<span style=\"font-family:'IBM Plex Mono',ui-monospace,monospace;font-size:12px\">").Append(E(content.Target.Key)).Append("</span> ");
            html.Append(E(content.Target.Title));
        }

        html.Append("</p>");
        if (excerpt is not null)
        {
            html.Append("<div style=\"margin:0 0 24px;padding:12px 16px;background:#F7F8FA;border-left:3px solid #1666CC;border-radius:0 8px 8px 0;font-size:14px;line-height:1.55\">")
                .Append(E(excerpt)).Append("</div>");
        }

        html.Append("<a href=\"").Append(E(content.OpenUrl))
            .Append("\" style=\"display:inline-block;background:#1666CC;color:#FFFFFF;font-weight:600;font-size:14px;padding:10px 18px;border-radius:8px;text-decoration:none\">")
            .Append(E(words.Open)).Append("</a></td></tr>")
            .Append("<tr><td style=\"padding:16px 32px 20px;border-top:1px solid #E6E9EE;font-size:12px;color:#5F6875;line-height:1.55\">")
            .Append(E(words.BecauseLead)).Append(" <b>").Append(E(typeLabel)).Append("</b>. ")
            .Append(E(words.ChangeIn)).Append(" <a href=\"").Append(E(content.SettingsUrl)).Append("\" style=\"color:#0F56AE;text-decoration:underline\">")
            .Append(E(words.Settings)).Append("</a>.<br>Notrelix · ").Append(E(content.WorkspaceName)).Append("</td></tr>")
            .Append("</table></td></tr></table></body></html>");

        return new NotificationEmail(subject, html.ToString(), text.ToString());
    }

    /// <summary>The one sentence of a notification ("Trần Minh Quân nhắc đến bạn"), or null for a type without email; the daily digest reuses it (UC-COL-D14).</summary>
    public static string? Headline(string? locale, string producedType, string? actorName)
    {
        if (NotificationTypes.FromProducedType(producedType) is null)
            return null;
        var words = IsVietnamese(locale) ? Vi : En;
        if (!words.Sentences.TryGetValue(producedType, out var sentence))
            return null;
        var actor = string.IsNullOrWhiteSpace(actorName) ? words.Someone : actorName.Trim();
        return sentence.Replace("{actor}", actor, StringComparison.Ordinal);
    }

    /// <summary>"trên" / "on", the word before the Item, Doc or Board a notification is about.</summary>
    public static string OnWord(string? locale) => IsVietnamese(locale) ? Vi.On : En.On;

    internal static bool IsVietnamese(string? locale) =>
        locale is not null && locale.StartsWith("vi", StringComparison.OrdinalIgnoreCase);

    private sealed record Words(
        string Someone,
        string On,
        string Open,
        string Because,
        string BecauseLead,
        string ChangeIn,
        string Settings,
        IReadOnlyDictionary<string, string> TypeLabels,
        IReadOnlyDictionary<string, string> Sentences);

    private static readonly Words En = new(
        "Someone",
        "on",
        "Open in Notrelix",
        "You get this email because email is on for {0}.",
        "You get this email because email is on for",
        "Change it in",
        "Notification settings",
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [NotificationTypes.Assigned] = "Assigned to you",
            [NotificationTypes.Mention] = "Mentions",
            [NotificationTypes.Approval] = "Needs your approval",
            [NotificationTypes.Overdue] = "Overdue items",
            [NotificationTypes.Watching] = "Items you follow change",
        },
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [NotificationTypes.MentionProducedType] = "{actor} mentioned you",
            [NotificationTypes.ItemAssignedProducedType] = "{actor} assigned you an item",
            [NotificationTypes.ItemAssigneeAddedProducedType] = "{actor} added an assignee to an item you follow",
            [NotificationTypes.ItemStatusChangedProducedType] = "{actor} changed the status of an item you follow",
            [NotificationTypes.ItemCommentedProducedType] = "{actor} commented on an item you follow",
            [NotificationTypes.CommentRepliedProducedType] = "{actor} replied to your comment",
            [NotificationTypes.PageCommentedProducedType] = "{actor} commented on a Doc you follow",
            [NotificationTypes.AutomationProducedType] = "An automation sent you a message",
            [NotificationTypes.ItemReminderProducedType] = "{actor} asked you for an update",
            [NotificationTypes.ExportReadyProducedType] = "Your export is ready",
            [NotificationTypes.FormSubmissionCreatedProducedType] = "A new form response arrived",
            [NotificationTypes.ItemDueTomorrowProducedType] = "An item of yours is due tomorrow",
            [NotificationTypes.ItemOverdueProducedType] = "An item of yours is overdue",
            [NotificationTypes.ItemDueReminderProducedType] = "An item of yours is due soon",
            [NotificationTypes.ApprovalRequestedProducedType] = "{actor} asked you to approve",
            [NotificationTypes.ApprovalApprovedProducedType] = "{actor} approved your request",
            [NotificationTypes.ApprovalRejectedProducedType] = "{actor} rejected your request",
        });

    private static readonly Words Vi = new(
        "Một người",
        "trên",
        "Mở trong Notrelix",
        "Bạn nhận email này vì đã bật email cho {0}.",
        "Bạn nhận email này vì đã bật email cho",
        "Đổi trong",
        "Cài đặt thông báo",
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [NotificationTypes.Assigned] = "Được giao việc",
            [NotificationTypes.Mention] = "Nhắc tên",
            [NotificationTypes.Approval] = "Cần bạn duyệt",
            [NotificationTypes.Overdue] = "Việc quá hạn",
            [NotificationTypes.Watching] = "Việc bạn theo dõi thay đổi",
        },
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [NotificationTypes.MentionProducedType] = "{actor} nhắc đến bạn",
            [NotificationTypes.ItemAssignedProducedType] = "{actor} giao cho bạn một việc",
            [NotificationTypes.ItemAssigneeAddedProducedType] = "{actor} thêm người làm vào một việc bạn theo dõi",
            [NotificationTypes.ItemStatusChangedProducedType] = "{actor} đổi trạng thái một việc bạn theo dõi",
            [NotificationTypes.ItemCommentedProducedType] = "{actor} bình luận trong một việc bạn theo dõi",
            [NotificationTypes.CommentRepliedProducedType] = "{actor} trả lời bình luận của bạn",
            [NotificationTypes.PageCommentedProducedType] = "{actor} bình luận trong một tài liệu bạn theo dõi",
            [NotificationTypes.AutomationProducedType] = "Một quy tắc tự động gửi bạn một tin",
            [NotificationTypes.ItemReminderProducedType] = "{actor} nhờ bạn cập nhật một việc",
            [NotificationTypes.ExportReadyProducedType] = "Tệp xuất của bạn đã sẵn sàng",
            [NotificationTypes.FormSubmissionCreatedProducedType] = "Có phản hồi biểu mẫu mới",
            [NotificationTypes.ItemDueTomorrowProducedType] = "Một việc của bạn đến hạn ngày mai",
            [NotificationTypes.ItemOverdueProducedType] = "Một việc của bạn đã quá hạn",
            [NotificationTypes.ItemDueReminderProducedType] = "Một việc của bạn sắp đến hạn",
            [NotificationTypes.ApprovalRequestedProducedType] = "{actor} nhờ bạn duyệt",
            [NotificationTypes.ApprovalApprovedProducedType] = "{actor} đã duyệt yêu cầu của bạn",
            [NotificationTypes.ApprovalRejectedProducedType] = "{actor} đã từ chối yêu cầu của bạn",
        });

    /// <summary>The outbox subject column holds 320 characters; an item name may hold 500, so the subject is cut with an ellipsis.</summary>
    public const int MaxSubjectLength = 300;

    internal static string Shorten(string text, int max)
    {
        if (text.Length <= max)
            return text;
        var cut = max - 1;
        if (char.IsHighSurrogate(text[cut - 1]))
            cut--;
        return text[..cut].TrimEnd() + "…";
    }
}
