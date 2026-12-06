using Notrelix.Application.Features.Documents.Collab.Services;

namespace Notrelix.Infrastructure.Documents.Collab;

/// <summary>
/// Redis <c>SET key NX EX 90</c> on the ticket id: the first authorize call wins, any replay (the same socket
/// retried, a stolen ticket, a second collab instance) loses. 90 seconds covers the 60 second ticket life plus
/// clock skew. Fails closed: when Redis is unreachable the ticket is refused.
/// </summary>
public sealed class RedisCollabTicketReplayGuard : ICollabTicketReplayGuard
{
    private static readonly TimeSpan Retention = TimeSpan.FromSeconds(90);
    private readonly IConnectionMultiplexer _redis;

    public RedisCollabTicketReplayGuard(IConnectionMultiplexer redis) => _redis = redis;

    public async Task<bool> TryConsumeAsync(string jti, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            return await _redis.GetDatabase().StringSetAsync($"notrelix:collab:ticket:{jti}", "1", Retention, When.NotExists);
        }
        catch (RedisException)
        {
            return false;
        }
    }
}
