using FluentAssertions;
using Notrelix.Domain.Integrations;
using Notrelix.Domain.Integrations.Connections;
using Notrelix.Domain.Integrations.Rules;

namespace Notrelix.Domain.Tests.Integrations.Rules;

/// <summary>UC-INT-H08: provider text becomes plain, bounded text and never markup.</summary>
public class ProviderTextTests
{
    [Fact]
    public void ATitleWithAScriptTag_IsKeptAsPlainText_WithoutTheScript()
    {
        var result = ProviderText.Plain("Review <script>alert(1)</script>budget");

        result.Text.Should().Be("Review budget");
        result.Issue.Should().Be(ProviderTextIssue.MarkupStripped);
    }

    [Theory]
    [InlineData("<b>Kick-off</b> <i>meeting</i>", "Kick-off meeting")]
    [InlineData("<img src=x onerror=alert(1)>Standup", "Standup")]
    [InlineData("<style>p{display:none}</style>Plan", "Plan")]
    [InlineData("<!-- hidden -->Plan", "Plan")]
    [InlineData("Plan <a href=\"javascript:alert(1)\">here</a>", "Plan here")]
    [InlineData("Plan <script>alert(1)", "Plan")]
    [InlineData("Plan <b", "Plan")]
    public void Markup_IsStripped(string raw, string expected)
    {
        ProviderText.Plain(raw).Text.Should().Be(expected);
    }

    [Fact]
    public void EscapedMarkup_BecomesLiteralText_AndIsNotDecodedTwice()
    {
        var result = ProviderText.Plain("Q&amp;A &lt;b&gt; &amp;lt;");

        result.Text.Should().Be("Q&A <b> &lt;");
        result.Issue.Should().Be(ProviderTextIssue.None);
    }

    [Fact]
    public void ControlCharactersAndRunsOfBlanks_AreCollapsedToOneSpace()
    {
        ProviderText.Plain("  a\u0000b\r\n\t c​ d  ").Text.Should().Be("ab c d");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void NothingToKeep_IsNullWithoutAnIssue(string? raw)
    {
        ProviderText.Plain(raw).Should().Be(new ProviderTextResult(null, ProviderTextIssue.None));
    }

    [Fact]
    public void AValueOfOnlyMarkup_IsDroppedWithAReason()
    {
        ProviderText.Plain("<script>alert(1)</script><b></b>").Should().Be(new ProviderTextResult(null, ProviderTextIssue.Dropped));
    }

    [Fact]
    public void ALongText_IsCutAtTheLimit_AndNeverInsideASurrogatePair()
    {
        var result = ProviderText.Plain(new string('a', 255) + "\U0001F600" + "tail", 256);

        result.Text.Should().Be(new string('a', 255));
        result.Issue.Should().Be(ProviderTextIssue.Truncated);
    }

    [Fact]
    public void APlainTitle_IsUnchanged()
    {
        ProviderText.Plain("Họp kế hoạch Q4").Should().Be(new ProviderTextResult("Họp kế hoạch Q4", ProviderTextIssue.None));
    }

    [Fact]
    public void AProviderAccountName_IsStoredAsPlainBoundedText_OnConnectAndOnReconnect()
    {
        var id = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        var connection = IntegrationConnection.Create(
            id, id, IntegrationProvider.Slack, id, now, providerAccountId: "T1",
            providerAccountName: "<b>Minh</b> An <script>steal()</script>");

        connection.ProviderAccountName.Should().Be("Minh An");

        connection.MarkExpired(null, now.AddMinutes(1));
        connection.Reconnect("T1", null, id, now.AddMinutes(2), new string('x', 400));

        connection.ProviderAccountName.Should().HaveLength(256);
    }
}
