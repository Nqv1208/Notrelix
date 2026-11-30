using Microsoft.Extensions.Options;
using Notrelix.Infrastructure.Configuration;

namespace Notrelix.Infrastructure.Tests.Email;

public sealed class FrontendOptionsTests
{
    private static IOptions<FrontendOptions> Valid(string url) =>
        Microsoft.Extensions.Options.Options.Create(new FrontendOptions { AppBaseUrl = new Uri(url) });

    [Fact]
    public void AValidAddressIsReturnedWithoutATrailingSlash() =>
        Valid("https://app.example.test/").AppBaseUrlOrNull().Should().Be("https://app.example.test");

    [Fact]
    public void AMissingAddressIsNull() =>
        Microsoft.Extensions.Options.Options.Create(new FrontendOptions { AppBaseUrl = null! }).AppBaseUrlOrNull().Should().BeNull();

    [Fact]
    public void ANonHttpAddressIsNull() =>
        Valid("ftp://app.example.test/").AppBaseUrlOrNull().Should().BeNull();

    [Fact]
    public void OptionsThatFailValidationAreNull()
    {
        var options = new Mock<IOptions<FrontendOptions>>();
        options.SetupGet(o => o.Value).Throws(new OptionsValidationException("Frontend", typeof(FrontendOptions), ["missing"]));

        options.Object.AppBaseUrlOrNull().Should().BeNull();
    }
}
