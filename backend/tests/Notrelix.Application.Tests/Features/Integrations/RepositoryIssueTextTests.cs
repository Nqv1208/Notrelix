using Notrelix.Application.Features.Integrations.Repositories.Sync;

namespace Notrelix.Application.Tests.Features.Integrations;

public sealed class RepositoryIssueTextTests
{
    [Theory]
    [InlineData("a <b>bold</b> <img src=x onerror=alert(1)> word", "a bold  word")]
    [InlineData("x<!-- hidden -->y<script>steal()</script>z", "xyz")]
    [InlineData("<<b>img src=x>kept", "kept")]
    [InlineData("List<string> and <https://example.com>", "List<string> and <https://example.com>")]
    [InlineData("open <!-- never closed", "open")]
    public void Body_KeepsNoHtml(string provider, string expected)
        => RepositoryIssueText.Body(provider, 1000).Should().Be(expected);

    [Fact]
    public void CutOrCleanedText_IsLossy_PlainTextIsNot()
    {
        RepositoryIssueText.Lossy("a\r\nb\n", RepositoryIssueText.Body("a\r\nb\n", 10)).Should().BeFalse();
        RepositoryIssueText.Lossy("abcdef", RepositoryIssueText.Body("abcdef", 3)).Should().BeTrue();
        RepositoryIssueText.Title("two\nlines\u0007", 100).Should().Be("two lines");
    }

    [Fact]
    public void APullRequest_IsNotAnIssue()
        => RepositoryIssueText.Read("""{"action":"opened","issue":{"number":1,"pull_request":{}}}""").Should().BeNull();
}
