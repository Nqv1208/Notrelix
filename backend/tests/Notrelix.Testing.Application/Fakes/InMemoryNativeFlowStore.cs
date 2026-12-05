using System.Security.Cryptography;
using Notrelix.Application.Features.Identity.OAuth.Native;

namespace Notrelix.Testing.Application.Fakes;

/// <summary>Native flows in memory: shown once, used up by the first confirm or cancel.</summary>
public sealed class InMemoryNativeFlowStore : INativeFlowStore
{
    private readonly Dictionary<string, NativeFlow> _flows = new(StringComparer.Ordinal);

    public int Count => _flows.Count;

    public Task<string> CreateAsync(NativeFlow flow, CancellationToken cancellationToken)
    {
        var id = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        _flows[id] = flow;
        return Task.FromResult(id);
    }

    public Task<NativeFlow?> ShowAsync(string flowId, string confirmHash, string bindingHash, CancellationToken cancellationToken)
    {
        if (!_flows.Remove(flowId, out var flow) || flow.Rendered)
            return Task.FromResult<NativeFlow?>(null);

        var shown = flow with { Rendered = true, ConfirmHash = confirmHash, BindingHash = bindingHash };
        _flows[flowId] = shown;
        return Task.FromResult<NativeFlow?>(shown);
    }

    public Task<NativeFlow?> ConsumeAsync(string flowId, CancellationToken cancellationToken) =>
        Task.FromResult(_flows.Remove(flowId, out var flow) ? flow : null);
}
