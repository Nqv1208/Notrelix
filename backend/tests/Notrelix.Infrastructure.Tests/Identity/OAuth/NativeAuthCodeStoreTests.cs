using Microsoft.AspNetCore.DataProtection;
using Notrelix.Application.Common.Caching;
using Notrelix.Application.Common.Security.Auth;
using Notrelix.Application.Features.Identity.OAuth.Native;
using Notrelix.Infrastructure.Identity.OAuth;

namespace Notrelix.Infrastructure.Tests.Identity.OAuth;

/// <summary>The code is 256 random bits, kept only as a hash, for sixty seconds, and the outcome behind it is encrypted.</summary>
public class NativeAuthCodeStoreTests
{
    private readonly Dictionary<string, (string Value, TimeSpan? Ttl)> _redis = new();
    private readonly NativeAuthCodeStore _store;

    public NativeAuthCodeStoreTests()
    {
        var cache = new Mock<IRedisCacheService>();
        cache.Setup(c => c.SetAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<TimeSpan?>(), It.IsAny<CancellationToken>()))
            .Returns<string, string, TimeSpan?, CancellationToken>((key, value, ttl, _) =>
            {
                _redis[key] = (value, ttl);
                return Task.CompletedTask;
            });
        cache.Setup(c => c.GetDeleteAsync<string>(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns<string, CancellationToken>((key, _) =>
            {
                var found = _redis.Remove(key, out var entry);
                return Task.FromResult<string?>(found ? entry.Value : null);
            });
        _store = new NativeAuthCodeStore(cache.Object, new EphemeralDataProtectionProvider());
    }

    private static NativeAuthCodeGrant Grant() =>
        new("desktop", new string('c', 43), new AuthResult { AccessToken = "access-secret", RefreshToken = "refresh-secret" });

    [Fact]
    public async Task TheCode_Has256BitsOfEntropy_IsNeverStoredAsIs_AndLivesSixtySeconds()
    {
        var code = await _store.IssueAsync(Grant(), CancellationToken.None);

        code.Length.Should().BeGreaterThanOrEqualTo(43, "32 random bytes in base64url");
        var entry = _redis.Should().ContainSingle().Subject;
        entry.Key.Should().NotContain(code);
        entry.Value.Ttl.Should().Be(TimeSpan.FromSeconds(60));
        entry.Value.Value.Should().NotContain("access-secret", "the session tokens behind the code are encrypted at rest");
    }

    [Fact]
    public async Task TwoCodes_AreNeverTheSame()
    {
        var first = await _store.IssueAsync(Grant(), CancellationToken.None);
        var second = await _store.IssueAsync(Grant(), CancellationToken.None);

        first.Should().NotBe(second);
    }

    [Fact]
    public async Task ACode_ReadsBackOnce()
    {
        var code = await _store.IssueAsync(Grant(), CancellationToken.None);

        var first = await _store.ConsumeAsync(code, CancellationToken.None);
        var second = await _store.ConsumeAsync(code, CancellationToken.None);

        first!.Auth.AccessToken.Should().Be("access-secret");
        first.Kind.Should().Be("desktop");
        second.Should().BeNull();
    }

    [Fact]
    public async Task AnUnknownCode_ReadsAsNothing() =>
        (await _store.ConsumeAsync("never-issued", CancellationToken.None)).Should().BeNull();
}
