using System.Text.Json;
using Notrelix.Domain.Identity.OAuth;
using Notrelix.Infrastructure.Identity.OAuth;

namespace Notrelix.Infrastructure.Tests.Identity.OAuth;

/// <summary>
/// GitHub, Google and Microsoft are the sign-in providers, set up the same way: switched off in the base
/// configuration with no secret in it, and ready with placeholders in Development. Apple is gone.
/// </summary>
public class OAuthProviderConfigTests
{
    private static readonly string[] Providers = ["GitHub", "Google", "Microsoft"];

    private static JsonElement Providers_(string file)
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "src", "Notrelix.API", file)))
            dir = Path.GetDirectoryName(dir);
        dir.Should().NotBeNull($"{file} is found from the test output upward");
        using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(dir!, "src", "Notrelix.API", file)));
        return doc.RootElement.GetProperty("OAuth").GetProperty("Providers").Clone();
    }

    [Fact]
    public void TheBaseConfiguration_SwitchesEveryProviderOff_AndHoldsNoSecret()
    {
        var providers = Providers_("appsettings.json");

        providers.EnumerateObject().Select(p => p.Name).Should().BeEquivalentTo(Providers);
        foreach (var provider in providers.EnumerateObject())
        {
            provider.Value.GetProperty("Enabled").GetBoolean().Should().BeFalse(provider.Name);
            provider.Value.GetProperty("ClientSecret").GetString().Should().BeEmpty(provider.Name);
            provider.Value.GetProperty("ClientId").GetString().Should().BeEmpty(provider.Name);
        }
    }

    [Fact]
    public void Development_HasThePlaceholdersOfAllThree_AndMicrosoftUsesTheCommonTenant()
    {
        var providers = Providers_("appsettings.Development.json");

        providers.EnumerateObject().Select(p => p.Name).Should().BeEquivalentTo(Providers);
        var microsoft = providers.GetProperty("Microsoft");
        microsoft.GetProperty("Enabled").GetBoolean().Should().BeTrue();
        microsoft.GetProperty("AuthorizationEndpoint").GetString().Should().Contain("/common/");
        microsoft.GetProperty("Issuer").GetString().Should().Contain("{tenantid}");
        microsoft.GetProperty("RedirectUri").GetString().Should().EndWith("/api/v1/auth/oauth/microsoft/callback");
    }

    [Fact]
    public void Apple_IsNotAProvider() =>
        Enum.GetNames<OAuthProvider>().Should().BeEquivalentTo(Providers);

    private static OAuthOptions Enabled(Action<Dictionary<string, string?>>? tweak = null)
    {
        var values = new Dictionary<string, string?>
        {
            ["ClientId"] = "id",
            ["ClientSecret"] = "secret",
            ["Authorization"] = "https://login.microsoftonline.com/common/oauth2/v2.0/authorize",
            ["Token"] = "https://login.microsoftonline.com/common/oauth2/v2.0/token",
            ["Jwks"] = "https://login.microsoftonline.com/common/discovery/v2.0/keys",
            ["Issuer"] = "https://login.microsoftonline.com/{tenantid}/v2.0",
        };
        tweak?.Invoke(values);
        return new OAuthOptions
        {
            Providers =
            {
                ["Microsoft"] = new OAuthProviderConfig
                {
                    Enabled = true,
                    ClientId = values["ClientId"]!,
                    ClientSecret = values["ClientSecret"]!,
                    AuthorizationEndpoint = values["Authorization"]!,
                    TokenEndpoint = values["Token"]!,
                    JwksUri = values["Jwks"],
                    Issuer = values["Issuer"],
                    RedirectUri = "http://localhost:8000/api/v1/auth/oauth/microsoft/callback",
                    Scopes = ["openid", "email", "profile"],
                },
            },
        };
    }

    [Fact]
    public void AnEnabledMicrosoft_WithItsKeysAndIssuer_IsValid() =>
        new OAuthOptionsValidator().Validate(null, Enabled()).Succeeded.Should().BeTrue();

    [Theory]
    [InlineData("Issuer")]
    [InlineData("Jwks")]
    [InlineData("ClientSecret")]
    public void AnEnabledMicrosoft_WithoutItsIssuerKeysOrSecret_RefusesToStart(string missing) =>
        new OAuthOptionsValidator().Validate(null, Enabled(v => v[missing] = "")).Failed.Should().BeTrue();

    [Fact]
    public void ADisabledMicrosoft_NeedsNothing()
    {
        var options = new OAuthOptions { Providers = { ["Microsoft"] = new OAuthProviderConfig { Enabled = false } } };

        new OAuthOptionsValidator().Validate(null, options).Succeeded.Should().BeTrue();
    }
}
