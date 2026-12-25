using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using Notrelix.Application.Common.Storage;

namespace Notrelix.Testing.Application.Fakes;

/// <summary>
/// Object storage in memory that keeps the <see cref="IStorageService"/> contract both real providers keep: writing to an existing key
/// fails, a failed write leaves nothing at the key, and deleting a missing object succeeds.
/// </summary>
public sealed class InMemoryStorageService : IStorageService
{
    private readonly ConcurrentDictionary<string, byte[]> _files = new(StringComparer.Ordinal);

    public IReadOnlyDictionary<string, byte[]> Files => _files;

    /// <summary>Runs before the object becomes visible. An exception here is a write that failed.</summary>
    public Func<string, Task>? Storing { get; set; }

    /// <summary>Runs once the object is visible, before the writer goes on. Holds the writer there; it must not throw.</summary>
    public Func<string, Task>? Stored { get; set; }

    public async Task WriteAsync(string key, Stream content, string contentType, CancellationToken cancellationToken)
    {
        if (_files.ContainsKey(key)) throw Exists();
        using var copy = new MemoryStream();
        await content.CopyToAsync(copy, cancellationToken);
        if (Storing is { } storing) await storing(key);
        if (!_files.TryAdd(key, copy.ToArray())) throw Exists();
        if (Stored is { } stored) await stored(key);

        static IOException Exists() => new("An object already exists at the requested key.");
    }

    public Task<Stream?> OpenReadAsync(string key, CancellationToken cancellationToken) =>
        Task.FromResult<Stream?>(_files.TryGetValue(key, out var bytes) ? new MemoryStream(bytes) : null);

    public Task DeleteAsync(string key, CancellationToken cancellationToken)
    {
        _files.TryRemove(key, out _);
        return Task.CompletedTask;
    }

    public async IAsyncEnumerable<StorageObjectInfo> ListAsync(string prefix, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        foreach (var key in _files.Keys.Where(k => k.StartsWith(prefix, StringComparison.Ordinal)))
            yield return new StorageObjectInfo(key, DateTimeOffset.UtcNow);
        await Task.CompletedTask;
    }
}
