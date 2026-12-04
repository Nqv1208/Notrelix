using Notrelix.Application.Features.Identity.OAuth;
using Notrelix.Application.Features.Identity.OAuth.Commands.StartNativeFlow;
using Notrelix.Application.Features.Identity.OAuth.Native;
using Notrelix.Testing.Application.Fakes;

namespace Notrelix.Application.Tests.Features.Identity.OAuth;

/// <summary>A native sign-in starts only when the app asks: its kind, a known provider, a PKCE challenge and the one return address.</summary>
public class StartNativeFlowTests
{
    private readonly InMemoryNativeFlowStore _store = new();
    private static readonly string Challenge = new('c', 43);

    private Task<Notrelix.Application.Common.Models.Result<string>> Start(
        string? kind = "desktop", string? provider = "github", string? email = null, string? challenge = null, string? returnUri = NativeAuthHandoff.ReturnUri) =>
        new StartNativeFlowCommandHandler(_store).Handle(new StartNativeFlowCommand
        {
            ClientKind = kind, Provider = provider, Email = email, CodeChallenge = challenge ?? Challenge, ReturnUri = returnUri,
        }, CancellationToken.None);

    [Theory]
    [InlineData("github")]
    [InlineData("Google")]
    [InlineData("microsoft")]
    public async Task AValidStart_KeepsTheFlow_AndAnswersItsId(string provider)
    {
        var result = await Start(provider: provider);

        result.Succeeded.Should().BeTrue();
        result.Data.Should().HaveLength(43);
        _store.Count.Should().Be(1);
    }

    [Fact]
    public async Task ACompanySignIn_NeedsTheEmail()
    {
        (await Start(provider: "sso")).Succeeded.Should().BeFalse();
        (await Start(provider: "sso", email: "ha@minhan.vn")).Succeeded.Should().BeTrue();
    }

    [Theory]
    [InlineData(null, "github", NativeAuthHandoff.ReturnUri)]
    [InlineData("web", "github", NativeAuthHandoff.ReturnUri)]
    [InlineData("desktop", "apple", NativeAuthHandoff.ReturnUri)]
    [InlineData("desktop", null, NativeAuthHandoff.ReturnUri)]
    [InlineData("desktop", "github", "https://evil.example/cb")]
    [InlineData("desktop", "github", "notrelix://auth/callback/")]
    [InlineData("desktop", "github", null)]
    public async Task AnythingElse_IsRefused_AndNothingIsKept(string? kind, string? provider, string? returnUri)
    {
        var result = await Start(kind, provider, returnUri: returnUri);

        result.TypedErrors.Single().Code.Should().Be(NativeAuthErrorCodes.InvalidRequest);
        _store.Count.Should().Be(0);
    }

    [Fact]
    public async Task AChallengeThatIsNotAnS256Digest_IsRefused() =>
        (await Start(challenge: "short")).Succeeded.Should().BeFalse();
}
