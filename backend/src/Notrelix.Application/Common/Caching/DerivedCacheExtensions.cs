namespace Notrelix.Application.Common.Caching;

/// <summary>
/// The derived read cache (UC-PLT-D04): Redis only ever holds a copy of something the database can recompute. A read goes
/// through the cache, falls back to the source on a miss and on any cache failure, and a failed store is ignored, so Redis
/// being down makes a read slower, never wrong or unavailable. The caller names the key (it must carry the tenant or
/// audience, e.g. a workspace id) and invalidates it after the commit that changes the source.
///
/// This is not for security state. OAuth state, step-up proofs, MFA challenges, the refresh rotation ledger and the MFA
/// code-use guard call the other <see cref="IRedisCacheService"/> methods directly and fail closed: with Redis down they
/// refuse, they never fall back to the database.
/// </summary>
public static class DerivedCacheExtensions
{
    public static async Task<T?> GetOrLoadAsync<T>(
        this IRedisCacheService cache,
        string key,
        Func<CancellationToken, Task<T?>> loadFromSource,
        TimeSpan expiration,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var cached = await cache.GetAsync<T>(key, cancellationToken);
            if (cached is not null)
            {
                return cached;
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Cache unreachable or the entry unreadable: the source answers.
        }

        var value = await loadFromSource(cancellationToken);
        if (value is not null)
        {
            try
            {
                await cache.SetAsync(key, value, expiration, cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // The next read loads from the source again.
            }
        }

        return value;
    }
}
