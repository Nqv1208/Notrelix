using System.Net;
using Notrelix.Application.Features.Collaboration.Notifications.Email;
using Notrelix.Domain.Collaboration.Preferences;

namespace Notrelix.Application.Tests.Features.Collaboration.Notifications;

/// <summary>UC-COL-D13: the words of one notification email (artboard Col-Email-Notification), in Vietnamese and English.</summary>
public sealed class NotificationEmailMessageTests
{
    private static NotificationEmailContent Mention(string? actor = "Trần Minh Quân", NotificationEmailTarget? target = null) => new(
        NotificationTypes.MentionProducedType,
        actor,
        "Minh An Group",
        target ?? new NotificationEmailTarget("ERP-142", "Chuyển dữ liệu khách hàng từ hệ thống cũ sang ERP"),
        "@Nguyễn Thu Hà chị xem giúp file A & B nhé.",
        "https://app.test/workspaces/w/boards/b?item=i",
        "https://app.test/workspaces/w/account/notifications");

    [Fact]
    public void AMention_ReadsAsTheArtboard_InVietnamese_UCCOLD13()
    {
        var email = NotificationEmailMessage.Render("vi-VN", Mention())!;

        email.Subject.Should().Be("Trần Minh Quân nhắc đến bạn · ERP-142 Chuyển dữ liệu khách hàng từ hệ thống cũ sang ERP");
        email.BodyText.Should().Contain("trên ERP-142 Chuyển dữ liệu khách hàng từ hệ thống cũ sang ERP");
        email.BodyText.Should().Contain("Bạn nhận email này vì đã bật email cho Nhắc tên.");
        email.BodyHtml.Should().Contain(">ERP-142</span>");
        email.BodyHtml.Should().Contain("file A &amp; B", "the excerpt is encoded");
        email.BodyHtml.Should().Contain("href=\"https://app.test/workspaces/w/boards/b?item=i\"");
        email.BodyHtml.Should().Contain($">{WebUtility.HtmlEncode("Mở trong Notrelix")}</a>");
        email.BodyHtml.Should().Contain($"<b>{WebUtility.HtmlEncode("Nhắc tên")}</b>");
    }

    [Fact]
    public void English_NoActor_AndNoTarget_StillRead_UCCOLD13()
    {
        var content = Mention(actor: null) with { Target = null, ProducedType = NotificationTypes.ItemOverdueProducedType };

        var email = NotificationEmailMessage.Render("en", content)!;

        email.Subject.Should().Be("An item of yours is overdue");
        email.BodyText.Should().Contain("email is on for Overdue items.");
        NotificationEmailMessage.Render("fr", Mention(actor: " "))!.Subject.Should().StartWith("Someone mentioned you");
    }

    [Fact]
    public void ALongItemName_IsCutSoTheSubjectFitsTheOutbox_UCCOLD13()
    {
        var email = NotificationEmailMessage.Render("vi", Mention(target: new NotificationEmailTarget("ERP-1", new string('Đ', 500))))!;

        email.Subject.Length.Should().BeLessThanOrEqualTo(NotificationEmailMessage.MaxSubjectLength);
        email.Subject.Should().EndWith("…");
        email.BodyText.Should().Contain(new string('Đ', 500), "only the subject is cut");
    }

    [Theory]
    [InlineData(NotificationTypes.ChatMentionProducedType)]
    [InlineData("work.item.unknown")]
    public void ChatAndUnknownTypes_HaveNoEmail_UCCOLD13(string producedType)
    {
        NotificationEmailMessage.Render("vi", Mention() with { ProducedType = producedType }).Should().BeNull();
    }
}
