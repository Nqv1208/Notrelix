using System.Text.Json;
using Notrelix.Application.Features.Identity.OAuth.Native;

namespace Notrelix.Infrastructure.Identity.OAuth;

/// <summary>
/// The one-time codes of native sign-ins. The code is 256 random bits and only its SHA-256 is a key; the sign-in
/// outcome (it can hold session tokens) is encrypted with the key ring and lives for sixty seconds.
/// </summary>
public sealed class NativeAuthCodeStore : INativeAuthCodeStore
{
    private const string KeyPrefix = "Notrelix_native_code:";

    private readonly IRedisCacheService _cache;
    private readonly IDataProtector _protector;

    public NativeAuthCodeStore(IRedisCacheService cache, IDataProtectionProvider provider)
    {
        _cache = cache;
        _protector = provider.CreateProtector("Notrelix.Auth.NativeHandoff.v1");
    }

    public async Task<string> IssueAsync(NativeAuthCodeGrant grant, CancellationToken cancellationToken)
    {
        var code = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        var value = _protector.Protect(JsonSerializer.Serialize(grant));
        await _cache.SetAsync(KeyOf(code), value, NativeAuthHandoff.CodeLifetime, cancellationToken);
        return code;
    }

    public async Task<NativeAuthCodeGrant?> ConsumeAsync(string code, CancellationToken cancellationToken)
    {
        // One atomic read-and-remove: two exchanges racing with the same code cannot both get it.
        var value = await _cache.GetDeleteAsync<string>(KeyOf(code), cancellationToken);
        if (value is null)
            return null;

        try
        {
            return JsonSerializer.Deserialize<NativeAuthCodeGrant>(_protector.Unprotect(value));
        }
        catch (Exception ex) when (ex is CryptographicException or JsonException)
        {
            return null;
        }
    }

    private static string KeyOf(string code) =>
        KeyPrefix + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(code))).ToLowerInvariant();
}
