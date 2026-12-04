using System.Security.Cryptography;
using Notrelix.Application.Features.Identity.OAuth.Native;

namespace Notrelix.Testing.Application.Fakes;

/// <summary>A single-use code store: consuming a code removes it, and <see cref="Expire"/> stands in for the sixty seconds passing.</summary>
public sealed class InMemoryNativeAuthCodeStore : INativeAuthCodeStore
{
    private readonly Dictionary<string, NativeAuthCodeGrant> _grants = new(StringComparer.Ordinal);

    public int Count => _grants.Count;

    public Task<string> IssueAsync(NativeAuthCodeGrant grant, CancellationToken cancellationToken)
    {
        var code = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        _grants[code] = grant;
        return Task.FromResult(code);
    }

    public Task<NativeAuthCodeGrant?> ConsumeAsync(string code, CancellationToken cancellationToken) =>
        Task.FromResult(_grants.Remove(code, out var grant) ? grant : null);

    public void Expire(string code) => _grants.Remove(code);
}
