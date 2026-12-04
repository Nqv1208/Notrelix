using Notrelix.Application.Features.Identity.OAuth;
using Notrelix.Application.Features.Identity.OAuth.Abstractions;
using Notrelix.Application.Features.Identity.OAuth.Commands.StartOAuthLogin;
using Notrelix.Application.Features.Identity.OAuth.DTOs;
using Notrelix.Application.Features.Identity.OAuth.Native;
using Notrelix.Domain.Identity.OAuth;

namespace Notrelix.Application.Tests.Features.Identity.OAuth;

/// <summary>Every provider starts the same way; the OpenID Connect ones also get a PKCE verifier and a nonce kept with the state.</summary>
public class StartOAuthLoginProviderTests : IdentityHandlerTestBase
{
    private readonly Mock<IOAuthOptionsProvider> _options = new();
    private readonly Mock<IOAuthProviderClient> _client = new();
    private readonly Mock<IOAuthStateStore> _store = new();

    private StartOAuthLoginCommandHandler Sut()
    {
        _options.Setup(o => o.IsProviderEnabled(It.IsAny<OAuthProvider>())).Returns(true);
        _options.Setup(o => o.GetRedirectUri(It.IsAny<OAuthProvider>())).Returns("http://localhost/cb");
        _client.Setup(c => c.BuildAuthorizationUrlAsync(It.IsAny<OAuthProvider>(), It.IsAny<OAuthAuthorizationRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new OAuthAuthorizationUrlResult("https://provider.example/authorize"));
        return new(_options.Object, _client.Object, _store.Object, DateTimeProviderMock.Object);
    }

    [Theory]
    [InlineData(OAuthProvider.GitHub, false)]
    [InlineData(OAuthProvider.Google, true)]
    [InlineData(OAuthProvider.Microsoft, true)]
    public async Task EachProvider_StartsAndKeepsItsState_WithPkceOnlyWhereItIsUsed(OAuthProvider provider, bool pkce)
    {
        OAuthLoginState? stored = null;
        _store.Setup(s => s.StoreAsync(It.IsAny<OAuthLoginState>(), It.IsAny<TimeSpan>(), It.IsAny<CancellationToken>()))
            .Callback<OAuthLoginState, TimeSpan, CancellationToken>((s, _, _) => stored = s)
            .Returns(Task.CompletedTask);

        var result = await Sut().Handle(
            new StartOAuthLoginCommand { Provider = provider, BrowserBinding = "binding" }, CancellationToken.None);

        result.Succeeded.Should().BeTrue();
        stored!.Provider.Should().Be(provider);
        stored.Flow.Should().Be(OAuthFlowKind.Login);
        stored.BindingHash.Should().NotBeNullOrEmpty();
        stored.Native.Should().BeNull();
        (stored.CodeVerifier is not null).Should().Be(pkce);
        _client.Verify(c => c.BuildAuthorizationUrlAsync(
            provider,
            It.Is<OAuthAuthorizationRequest>(r => (r.CodeChallenge != null) == pkce),
            It.IsAny<CancellationToken>()));
    }

    [Fact]
    public async Task ANativeStart_KeepsTheAppAndItsChallengeWithTheState_AndTheBrowserBinding()
    {
        OAuthLoginState? stored = null;
        _store.Setup(s => s.StoreAsync(It.IsAny<OAuthLoginState>(), It.IsAny<TimeSpan>(), It.IsAny<CancellationToken>()))
            .Callback<OAuthLoginState, TimeSpan, CancellationToken>((s, _, _) => stored = s)
            .Returns(Task.CompletedTask);
        var native = new NativeLoginContext("mobile", new string('c', 43), "flow-1");

        await Sut().Handle(
            new StartOAuthLoginCommand { Provider = OAuthProvider.Google, BrowserBinding = "binding", Native = native }, CancellationToken.None);

        stored!.Native.Should().Be(native);
        stored.BindingHash.Should().Be(StateBinding.Hash("binding"));
    }

    [Fact]
    public async Task ADisabledProvider_IsUnavailable_AndNothingIsStored()
    {
        var sut = Sut();
        _options.Setup(o => o.IsProviderEnabled(OAuthProvider.Microsoft)).Returns(false);

        var result = await sut.Handle(
            new StartOAuthLoginCommand { Provider = OAuthProvider.Microsoft, BrowserBinding = "binding" }, CancellationToken.None);

        result.TypedErrors.Single().Code.Should().Be(OAuthLoginErrorCodes.ProviderUnavailable);
        _store.VerifyNoOtherCalls();
    }
}
