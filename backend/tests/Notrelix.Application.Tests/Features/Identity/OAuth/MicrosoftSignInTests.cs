using Notrelix.Application.Features.Accounts.Public.PersonalAccountProvisioning;
using Notrelix.Application.Features.Identity.OAuth;
using Notrelix.Application.Features.Identity.OAuth.Abstractions;
using Notrelix.Application.Features.Identity.OAuth.Commands.CompleteOAuthLogin;
using Notrelix.Application.Features.Identity.OAuth.DTOs;
using Notrelix.Application.Features.Identity.OAuth.Native;
using Notrelix.Domain.Identity.OAuth;
using Notrelix.Domain.Identity.Users;

namespace Notrelix.Application.Tests.Features.Identity.OAuth;

/// <summary>
/// Microsoft carries no verified-email claim, so it never creates an account: an identity that is not linked is refused
/// with its own code, whatever email it claims. A native flow has no browser cookie; the PKCE-bound code stands in for it.
/// </summary>
public class MicrosoftSignInTests : IdentityHandlerTestBase
{
    private readonly Mock<IOAuthStateStore> _state = new();
    private readonly Mock<IOAuthProviderClient> _provider = new();
    private readonly Mock<IAccountProvisioningActions> _provisioning = new();

    private CompleteOAuthLoginCommandHandler CreateSut() => new(
        _state.Object, _provider.Object, new Mock<IOAuthOptionsProvider>().Object,
        IdentityContextMock.Object, _provisioning.Object, SessionIssuerMock.Object,
        ChallengeStoreMock.Object, Mock.Of<Notrelix.Application.Features.Accounts.Public.Security.IAccountSecurityPolicyFacts>(),
        PasswordHasherMock.Object, DateTimeProviderMock.Object, IntegrationEventCollectorMock.Object,
        new Mock<ILogger<CompleteOAuthLoginCommandHandler>>().Object,
        new Notrelix.Testing.Application.Fakes.FakeAccountSsoFacts());

    private void StateIs(OAuthProvider provider, NativeLoginContext? native = null, string? bindingHash = null) =>
        _state.Setup(s => s.ConsumeAsync("state", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new OAuthLoginState(
                "state", "nonce", "verifier", provider, null, TestNow.AddMinutes(10), BindingHash: bindingHash, Native: native));

    private void ProviderSays(OAuthProvider provider, bool emailVerified) =>
        _provider.Setup(p => p.RedeemCodeAsync(provider, It.IsAny<OAuthCodeRedemptionRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ExternalOAuthProfile(
                provider, "subject-1", "person@example.com", emailVerified, "Person", null,
                Notrelix.Domain.SharedKernel.JsonValue.Create("{}")));

    private static CompleteOAuthLoginCommand Callback(OAuthProvider provider, string? binding = null) => new()
    {
        Provider = provider,
        Code = "code",
        State = "state",
        BrowserBinding = binding,
    };

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AnUnlinkedMicrosoftIdentity_CreatesNoAccount_WhateverItsEmailClaims(bool emailVerified)
    {
        StateIs(OAuthProvider.Microsoft, bindingHash: StateBinding.Hash("binding"));
        ProviderSays(OAuthProvider.Microsoft, emailVerified);

        var result = await CreateSut().Handle(Callback(OAuthProvider.Microsoft, "binding"), CancellationToken.None);

        result.Succeeded.Should().BeFalse();
        result.TypedErrors.Single().Code.Should().Be(OAuthLoginErrorCodes.NotLinked);
        _provisioning.Verify(p => p.ProvisionPersonalAccountAsync(
            It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>()), Times.Never);
        SessionIssuerMock.Verify(s => s.IssueAsync(It.IsAny<User>(), It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public void TheNotLinkedCode_ReachesThePageAsItIs() =>
        OAuthLoginErrorCodes.Normalize(OAuthLoginErrorCodes.NotLinked).Should().Be("identity.oauth.not-linked");

    [Fact]
    public async Task AnUnlinkedGoogleIdentityWithAnUnverifiedEmail_IsRefusedAsUnverified_NotAsUnlinked()
    {
        StateIs(OAuthProvider.Google, bindingHash: StateBinding.Hash("binding"));
        ProviderSays(OAuthProvider.Google, emailVerified: false);

        var result = await CreateSut().Handle(Callback(OAuthProvider.Google, "binding"), CancellationToken.None);

        result.TypedErrors.Single().Code.Should().Be(OAuthLoginErrorCodes.EmailUnverified);
    }

    [Fact]
    public async Task ANativeFlow_StillNeedsTheBrowserBindingTheConfirmationSet()
    {
        var native = new NativeLoginContext("desktop", new string('a', 43), "flow-1");
        StateIs(OAuthProvider.GitHub, native: native, bindingHash: StateBinding.Hash("binding"));

        var elsewhere = await CreateSut().Handle(
            Callback(OAuthProvider.GitHub) with { Error = "access_denied" }, CancellationToken.None);

        elsewhere.TypedErrors.Single().Code.Should().Be(
            OAuthLoginErrorCodes.StateInvalid, "a callback from a browser that did not confirm the flow is refused");

        StateIs(OAuthProvider.GitHub, native: native, bindingHash: StateBinding.Hash("binding"));
        var confirmed = await CreateSut().Handle(
            Callback(OAuthProvider.GitHub, "binding") with { Error = "access_denied" }, CancellationToken.None);

        confirmed.TypedErrors.Single().Code.Should().Be(OAuthLoginErrorCodes.Denied, "the confirming browser reads the provider's answer");
    }

    [Fact]
    public async Task ABrowserFlowWithoutItsCookie_IsStillRefused()
    {
        StateIs(OAuthProvider.GitHub, bindingHash: StateBinding.Hash("binding"));

        var result = await CreateSut().Handle(
            Callback(OAuthProvider.GitHub) with { Error = "access_denied" }, CancellationToken.None);

        result.TypedErrors.Single().Code.Should().Be(OAuthLoginErrorCodes.StateInvalid);
    }
}
