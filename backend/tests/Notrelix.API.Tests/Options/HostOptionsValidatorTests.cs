using Notrelix.API.Options;

namespace Notrelix.API.Tests.Options;

public sealed class HostOptionsValidatorTests
{
    [Fact]
    public void The_shipped_defaults_are_valid()
    {
        new SecurityHeaderOptionsValidator().Validate(null, new SecurityHeaderOptions()).Succeeded.Should().BeTrue();
        new OAuthRedirectOptionsValidator().Validate(null, new OAuthRedirectOptions()).Succeeded.Should().BeTrue();
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("default-src 'self';\r\nSet-Cookie: x=1")]
    public void An_empty_or_multi_line_policy_fails_while_csp_is_on(string policy)
    {
        var result = new SecurityHeaderOptionsValidator().Validate(
            null, new SecurityHeaderOptions { ContentSecurityPolicy = policy });

        result.Failed.Should().BeTrue();
        result.FailureMessage.Should().Contain("SecurityHeaders:ContentSecurityPolicy");
    }

    [Fact]
    public void The_policy_is_not_checked_while_csp_is_off()
    {
        new SecurityHeaderOptionsValidator().Validate(
            null, new SecurityHeaderOptions { EnableCsp = false, ContentSecurityPolicy = "" }).Succeeded.Should().BeTrue();
    }

    [Theory]
    [InlineData("")]
    [InlineData("auth/callback")]
    [InlineData("//evil.example/callback")]
    [InlineData("/\\evil.example")]
    [InlineData("javascript:alert(1)")]
    [InlineData("ftp://example.com/x")]
    public void A_redirect_that_is_not_a_local_path_or_an_http_url_fails(string url)
    {
        var result = new OAuthRedirectOptionsValidator().Validate(
            null, new OAuthRedirectOptions { FrontendFailureUrl = url });

        result.Failed.Should().BeTrue();
        result.FailureMessage.Should().Contain("FrontendFailureUrl");
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/sign-in?step=mfa")]
    [InlineData("http://localhost:3080/auth/callback")]
    [InlineData("https://app.example.com/auth/callback")]
    public void A_local_path_or_an_http_url_is_accepted(string url)
    {
        new OAuthRedirectOptionsValidator().Validate(
            null, new OAuthRedirectOptions { FrontendSuccessUrl = url }).Succeeded.Should().BeTrue();
    }
}
