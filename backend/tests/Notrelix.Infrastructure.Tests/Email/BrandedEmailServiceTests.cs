using Microsoft.Extensions.Options;
using Notrelix.Application.Common.Email;
using Notrelix.Infrastructure.Configuration;
using Notrelix.Infrastructure.Email;

namespace Notrelix.Infrastructure.Tests.Email;

public sealed class BrandedEmailServiceTests
{
    private static (BrandedEmailService Sut, List<EmailDeliveryRequest> Sent) Create()
    {
        var sent = new List<EmailDeliveryRequest>();
        var inner = new Mock<IEmailService>();
        inner.Setup(s => s.SendAsync(It.IsAny<EmailDeliveryRequest>(), It.IsAny<CancellationToken>()))
            .Callback<EmailDeliveryRequest, CancellationToken>((r, _) => sent.Add(r))
            .ReturnsAsync(new EmailDeliveryResult("test", null));
        var options = Microsoft.Extensions.Options.Options.Create(new FrontendOptions { AppBaseUrl = new Uri("https://app.example.test") });
        return (new BrandedEmailService(inner.Object, options), sent);
    }

    private static EmailDeliveryRequest Request(string html) => new("a@b.test", null, "Subject", html, "plain", "key");

    [Fact]
    public async Task AFragmentIsWrappedOnce()
    {
        var (sut, sent) = Create();

        await sut.SendAsync(Request(EmailBlocks.Heading("Hello")));

        var html = sent.Single().BodyHtml;
        html.Should().StartWith("<!DOCTYPE html>").And.Contain("Hello").And.Contain("https://app.example.test/email/notrelix-mark.png");
        html.Split("<!DOCTYPE", StringSplitOptions.None).Should().HaveCount(2);
        sent.Single().BodyText.Should().Be("plain");
    }

    [Theory]
    [InlineData("<!DOCTYPE html><html><body>old</body></html>")]
    [InlineData("  <html><body>old</body></html>")]
    [InlineData("<!doctype html><html></html>")]
    public async Task AFullDocumentPassesThroughUnchanged(string html)
    {
        var (sut, sent) = Create();

        await sut.SendAsync(Request(html));

        sent.Single().BodyHtml.Should().Be(html);
    }

    [Fact]
    public async Task WithoutAnAppAddress_TheMailStillGoesOutWrappedWithoutLogoOrAppLink()
    {
        var sent = new List<EmailDeliveryRequest>();
        var inner = new Mock<IEmailService>();
        inner.Setup(s => s.SendAsync(It.IsAny<EmailDeliveryRequest>(), It.IsAny<CancellationToken>()))
            .Callback<EmailDeliveryRequest, CancellationToken>((r, _) => sent.Add(r))
            .ReturnsAsync(new EmailDeliveryResult("test", null));
        var options = new Mock<IOptions<FrontendOptions>>();
        options.SetupGet(o => o.Value).Throws(new OptionsValidationException("Frontend", typeof(FrontendOptions), ["Frontend:AppBaseUrl is missing"]));

        await new BrandedEmailService(inner.Object, options.Object).SendAsync(Request(EmailBlocks.Heading("Hello")));

        var html = sent.Single().BodyHtml;
        html.Should().StartWith("<!DOCTYPE html>").And.Contain("Hello").And.NotContain("<img").And.NotContain("href=");
    }
}
