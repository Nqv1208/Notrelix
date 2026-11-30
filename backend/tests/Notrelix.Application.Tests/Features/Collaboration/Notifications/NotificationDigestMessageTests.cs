using Notrelix.Application.Features.Collaboration.Notifications.Email;

namespace Notrelix.Application.Tests.Features.Collaboration.Notifications;

/// <summary>UC-COL-D14: the words of the daily digest (artboard Col-Email-Digest), in Vietnamese and English.</summary>
public sealed class NotificationDigestMessageTests
{
    private static NotificationDigestContent Content(int total) => new(
        "Minh An Group",
        [
            new NotificationDigestLine("Trần Minh Quân nhắc đến bạn", new NotificationEmailTarget("ERP-142", "Chuyển dữ liệu khách hàng")),
            new NotificationDigestLine("Võ Khánh Linh bình luận trong một tài liệu bạn theo dõi", new NotificationEmailTarget(null, "Quy trình <nhận> hoá đơn")),
        ],
        total,
        "https://app.test/workspaces/w/inbox",
        "https://app.test/workspaces/w/account/notifications");

    [Fact]
    public void SevenUnread_ShowTheLines_AndTheRestAsAndMore_UCCOLD14()
    {
        var email = NotificationDigestMessage.Render("vi", Content(7));

        email.Subject.Should().Be("Tóm tắt hằng ngày · 7 thông báo bạn chưa đọc");
        email.BodyText.Should().Contain("- Trần Minh Quân nhắc đến bạn").And.Contain("trên ERP-142 Chuyển dữ liệu khách hàng");
        email.BodyText.Should().Contain("và 5 thông báo khác");
        email.BodyText.Should().Contain("Trong 24 giờ qua.");
        email.BodyText.Should().Contain("https://app.test/workspaces/w/inbox");
        email.BodyHtml.Should().Contain("&lt;nhận&gt;", "every value is encoded");
        email.BodyHtml.Should().Contain("href=\"https://app.test/workspaces/w/account/notifications\"");
    }

    [Fact]
    public void English_WithNothingMore_HasNoAndMoreLine_UCCOLD14()
    {
        var email = NotificationDigestMessage.Render("en-US", Content(2));

        email.Subject.Should().Be("Daily digest · 2 notifications you have not read");
        email.BodyText.Should().NotContain("more");
        email.BodyText.Should().Contain("email is on for Daily digest.");
    }
}
