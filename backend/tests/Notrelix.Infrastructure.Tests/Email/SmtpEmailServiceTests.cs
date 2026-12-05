using System.Net.Mail;
using Notrelix.Application.Common.Email;
using Notrelix.Infrastructure.Email;

namespace Notrelix.Infrastructure.Tests.Email;

public sealed class SmtpEmailServiceTests
{
    private static readonly MailAddress From = new("from@example.test", "Notrelix");

    [Fact]
    public void WithATextPart_TheTextViewComesFirstAndTheHtmlViewLast()
    {
        using var message = SmtpEmailService.BuildMessage(
            new EmailDeliveryRequest("a@b.test", null, "Subject", "<p>Xin chào</p>", "Xin chào", "key"), From);

        message.Body.Should().BeEmpty();
        message.AlternateViews.Should().HaveCount(2);
        message.AlternateViews[0].ContentType.MediaType.Should().Be("text/plain");
        message.AlternateViews[1].ContentType.MediaType.Should().Be("text/html");
        message.AlternateViews.Should().OnlyContain(v => v.ContentType.CharSet == "utf-8");
        new StreamReader(message.AlternateViews[1].ContentStream).ReadToEnd().Should().Be("<p>Xin chào</p>");
    }

    [Fact]
    public void WithoutATextPart_TheBodyIsTheHtml()
    {
        using var message = SmtpEmailService.BuildMessage(
            new EmailDeliveryRequest("a@b.test", null, "Subject", "<p>Hi</p>", null, "key"), From);

        message.Body.Should().Be("<p>Hi</p>");
        message.IsBodyHtml.Should().BeTrue();
        message.AlternateViews.Should().BeEmpty();
    }
}
