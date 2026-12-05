using System.Text.Json;
using Notrelix.Application.Features.Identity.OAuth.Native;

namespace Notrelix.Infrastructure.Identity.OAuth;

/// <summary>The native flows waiting for the person's confirmation: ten minutes, one id (256 random bits, kept only as a hash) each.</summary>
public sealed class NativeFlowStore : INativeFlowStore
{
    private const string KeyPrefix = "Notrelix_native_flow:";

    private readonly IRedisCacheService _cache;

    public NativeFlowStore(IRedisCacheService cache) => _cache = cache;

    public async Task<string> CreateAsync(NativeFlow flow, CancellationToken cancellationToken)
    {
        var id = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        await _cache.SetAsync(KeyOf(id), JsonSerializer.Serialize(flow), NativeAuthHandoff.FlowLifetime, cancellationToken);
        return id;
    }

    public async Task<NativeFlow?> ShowAsync(string flowId, string confirmHash, string bindingHash, CancellationToken cancellationToken)
    {
        // Read and remove in one step: of two browsers racing to show the flow, only one gets it.
        var flow = await ConsumeAsync(flowId, cancellationToken);
        if (flow is null || flow.Rendered)
            return null;

        var shown = flow with { Rendered = true, ConfirmHash = confirmHash, BindingHash = bindingHash };
        await _cache.SetAsync(KeyOf(flowId), JsonSerializer.Serialize(shown), NativeAuthHandoff.FlowLifetime, cancellationToken);
        return shown;
    }

    public async Task<NativeFlow?> ConsumeAsync(string flowId, CancellationToken cancellationToken)
    {
        var value = await _cache.GetDeleteAsync<string>(KeyOf(flowId), cancellationToken);
        return value is null ? null : JsonSerializer.Deserialize<NativeFlow>(value);
    }

    private static string KeyOf(string flowId) =>
        KeyPrefix + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(flowId))).ToLowerInvariant();
}
