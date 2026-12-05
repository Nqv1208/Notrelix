using Notrelix.Application.Common.Email;

namespace Notrelix.Application.Tests.Common.Email;

public sealed class EmailLayoutTests
{
    private static readonly EmailBrand Brand = EmailBrand.FromAppBaseUrl("https://app.example.test/");

    [Fact]
    public void WrapPutsTheRealLogoAndTheWordmarkInTheHeader()
    {
        var html = EmailLayout.Wrap(EmailBlocks.Paragraph("Hello"), Brand);

        html.Should().Contain("src=\"https://app.example.test/email/notrelix-mark.png\"")
            .And.Contain("alt=\"Notrelix\"")
            .And.Contain("lang=\"en\"")
            .And.Contain("name=\"color-scheme\"")
            .And.Contain("role=\"presentation\"")
            .And.Contain("href=\"https://app.example.test\"");
    }

    [Fact]
    public void WrapHoistsThePreheaderAboveTheCard_AndHidesIt()
    {
        var html = EmailLayout.Wrap(EmailBlocks.Preheader("Inbox preview") + EmailBlocks.Heading("Title"), Brand);

        html.IndexOf("Inbox preview", StringComparison.Ordinal).Should().BeLessThan(html.IndexOf("alt=\"Notrelix\"", StringComparison.Ordinal));
        html.Should().Contain("display:none").And.Contain("mso-hide:all");
    }

    [Fact]
    public void EveryInsertedValueIsEncoded()
    {
        const string evil = "<script>alert(1)</script>";
        var html = EmailLayout.Wrap(
            EmailBlocks.Heading(evil) + EmailBlocks.Paragraph(evil) + EmailBlocks.SmallPrint(evil) + EmailBlocks.Code(evil)
            + EmailBlocks.Facts([(evil, evil)]) + EmailBlocks.Callout(evil, EmailTone.Danger) + EmailBlocks.Button(evil, "https://x.test/?a=1&b=<2>")
            + EmailBlocks.Item(evil, evil, evil, evil, "https://x.test"),
            Brand,
            evil);

        html.Should().NotContain("<script>").And.Contain("&lt;script&gt;");
        html.Should().Contain("a=1&amp;b=&lt;2&gt;");
    }

    [Theory]
    [InlineData("javascript:alert(1)")]
    [InlineData("data:text/html,x")]
    [InlineData("/relative")]
    [InlineData("")]
    public void ANonHttpLinkIsNeverAnHref(string url)
    {
        var html = EmailBlocks.Button("Open", url) + EmailBlocks.Link("Open", url);

        html.Should().NotContain("href=").And.Contain("Open");
    }

    [Fact]
    public void AnHttpsButtonIsALinkWithAPasteFallback()
    {
        var html = EmailBlocks.Button("Open Notrelix", "https://app.example.test/x");

        html.Should().Contain("href=\"https://app.example.test/x\"").And.Contain("Or paste this link").And.Contain("#1666cc");
    }

    [Fact]
    public void TheWelcomeMailHasNoButtonWithoutAnAppAddress()
    {
        EmailTemplateService.Welcome("Mai", null).Should().NotContain("href=");
        EmailTemplateService.Welcome("Mai", "https://app.example.test/").Should().Contain("href=\"https://app.example.test/\"");
        EmailLayout.Wrap(EmailBlocks.Heading("x"), EmailBrand.None).Should().NotContain("<img").And.Contain("Notrelix");
    }

    [Fact]
    public void TheBrandPaletteIsUsed_AndTheOldPurpleIsGone()
    {
        var html = EmailLayout.Wrap(EmailBlocks.Callout("x", EmailTone.Warning), Brand);

        html.Should().Contain("#1666cc").And.Contain("#ff1e56").And.Contain("#1e90ff").And.Contain("#f7f8fa");
        html.ToLowerInvariant().Should().NotContain("#7c3aed").And.NotContain("#4f46e5");
    }

    [Fact]
    public void ThereIsNoPurpleLeftAnywhereInTheBackendSources()
    {
        var root = AppContext.BaseDirectory;
        while (root is not null && !Directory.Exists(Path.Combine(root, "src", "Notrelix.Application")))
            root = Path.GetDirectoryName(root);
        if (root is null)
            return; // run outside a checkout

        var offenders = Directory.EnumerateFiles(Path.Combine(root, "src"), "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
            .Where(f =>
            {
                var text = File.ReadAllText(f);
                return text.Contains("#7c3aed", StringComparison.OrdinalIgnoreCase) || text.Contains("#4f46e5", StringComparison.OrdinalIgnoreCase);
            })
            .ToList();

        offenders.Should().BeEmpty();
    }
}
