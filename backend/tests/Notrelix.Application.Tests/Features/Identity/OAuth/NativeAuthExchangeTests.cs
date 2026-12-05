using System.Security.Cryptography;
using System.Text;
using Notrelix.Application.Common.Security.Auth;
using Notrelix.Application.Features.Identity.OAuth.Commands.ExchangeNativeAuthCode;
using Notrelix.Application.Features.Identity.OAuth.Native;
using Notrelix.Testing.Application.Fakes;

namespace Notrelix.Application.Tests.Features.Identity.OAuth;

/// <summary>
/// The one-time code a native app gets from the system browser is only worth something to the app that holds the PKCE
/// verifier, once, for the client kind it was issued to. Every refusal burns the code.
/// </summary>
public class NativeAuthExchangeTests
{
    private const string Verifier = "dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk-abc";
    private static readonly string Challenge = Convert.ToBase64String(SHA256.HashData(Encoding.ASCII.GetBytes(Verifier)))
        .TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private readonly InMemoryNativeAuthCodeStore _store = new();

    private ExchangeNativeAuthCodeCommandHandler Sut() => new(_store, new Mock<ILogger<ExchangeNativeAuthCodeCommandHandler>>().Object);

    private async Task<string> IssueAsync(string kind = "desktop") =>
        await _store.IssueAsync(
            new NativeAuthCodeGrant(kind, Challenge, new AuthResult { AccessToken = "access", RefreshToken = "refresh" }),
            CancellationToken.None);

    private static ExchangeNativeAuthCodeCommand Exchange(string code, string verifier = Verifier, string? kind = "desktop") =>
        new() { Code = code, CodeVerifier = verifier, ClientKind = kind };

    [Fact]
    public async Task TheRightVerifierAndClientKind_GivesTheSessionOnce()
    {
        var code = await IssueAsync();

        var result = await Sut().Handle(Exchange(code), CancellationToken.None);

        result.Succeeded.Should().BeTrue();
        result.Data!.AccessToken.Should().Be("access");
    }

    [Fact]
    public async Task AWrongVerifier_IsRefused_AndTheCodeIsBurned()
    {
        var code = await IssueAsync();

        var wrong = await Sut().Handle(Exchange(code, verifier: new string('a', 43)), CancellationToken.None);
        var retry = await Sut().Handle(Exchange(code), CancellationToken.None);

        wrong.Succeeded.Should().BeFalse();
        wrong.TypedErrors.Single().Code.Should().Be(NativeAuthErrorCodes.VerifierInvalid);
        retry.TypedErrors.Single().Code.Should().Be(NativeAuthErrorCodes.CodeInvalid, "one wrong guess uses the code up");
    }

    [Fact]
    public async Task AReusedCode_IsRefused()
    {
        var code = await IssueAsync();
        (await Sut().Handle(Exchange(code), CancellationToken.None)).Succeeded.Should().BeTrue();

        var again = await Sut().Handle(Exchange(code), CancellationToken.None);

        again.Succeeded.Should().BeFalse();
        again.TypedErrors.Single().Code.Should().Be(NativeAuthErrorCodes.CodeInvalid);
    }

    [Fact]
    public async Task AnExpiredCode_IsRefused()
    {
        var code = await IssueAsync();
        _store.Expire(code);

        var result = await Sut().Handle(Exchange(code), CancellationToken.None);

        result.TypedErrors.Single().Code.Should().Be(NativeAuthErrorCodes.CodeInvalid);
    }

    [Theory]
    [InlineData("mobile")]
    [InlineData(null)]
    public async Task AnotherClientKind_IsRefused_AndTheCodeIsBurned(string? askedBy)
    {
        var code = await IssueAsync("desktop");

        var wrongKind = await Sut().Handle(Exchange(code, kind: askedBy), CancellationToken.None);
        var rightKind = await Sut().Handle(Exchange(code), CancellationToken.None);

        wrongKind.TypedErrors.Single().Code.Should().Be(NativeAuthErrorCodes.ClientMismatch);
        rightKind.TypedErrors.Single().Code.Should().Be(NativeAuthErrorCodes.CodeInvalid);
    }

    [Fact]
    public void TheVerifierMustBeBase64UrlOf43To128Characters()
    {
        var validator = new ExchangeNativeAuthCodeCommandValidator();

        validator.Validate(Exchange("c", verifier: "short")).IsValid.Should().BeFalse();
        validator.Validate(Exchange("c", verifier: new string('+', 50))).IsValid.Should().BeFalse();
        validator.Validate(Exchange("c", kind: null)).IsValid.Should().BeFalse("the header is required");
        validator.Validate(Exchange("c")).IsValid.Should().BeTrue();
    }

    [Theory]
    [InlineData("notrelix://auth/callback", true)]
    [InlineData("notrelix://auth/callback/", false)]
    [InlineData("notrelix://auth/callback?x=1", false)]
    [InlineData("https://evil.example/cb", false)]
    [InlineData("", false)]
    public void OnlyTheRegisteredReturnAddressIsAccepted(string candidate, bool accepted) =>
        (candidate == NativeAuthHandoff.ReturnUri).Should().Be(accepted);
}
