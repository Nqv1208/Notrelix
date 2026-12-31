using Notrelix.Application.Features.Documents.Collab.Commands.AuthorizeCollabSession;
using Notrelix.Application.Features.Documents.Collab.Queries.ResolveCollabAccess;
using Notrelix.Application.Features.Documents.Collab.Services;
using Notrelix.Infrastructure.Data.Audit;

namespace Notrelix.API.Collab;

/// <summary>What the collab server learns about an accepted socket.</summary>
public sealed record CollabAuthorizeResponse(
    Guid PageId, Guid UserId, Guid AccountId, Guid WorkspaceId, string Mode, int Epoch, string DisplayName, string Color, int SchemaVersion);

/// <summary>The people of one page whose session ended (<c>Revoked</c>) or dropped to read-only (<c>Downgraded</c>).</summary>
/// <param name="Epoch">The current generation of the shared document, when anyone still has a session.</param>
public sealed record CollabRecheckResponse(IReadOnlyList<Guid> Revoked, IReadOnlyList<Guid> Downgraded, int? Epoch = null);

public interface ICollabSessionAuthorizer
{
    /// <summary>Verifies the ticket, consumes it, and re-decides access as its person. Null is the one uniform refusal.</summary>
    Task<CollabAuthorizeResponse?> AuthorizeAsync(string ticket, CancellationToken cancellationToken);

    Task<CollabRecheckResponse> RecheckAsync(Guid pageId, IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken);
}

/// <summary>
/// Decides collab access for people other than the caller of the HTTP request (the collab server calls with its
/// own credential): each decision runs the page's gates through the Application pipeline in a fresh scope as that
/// person, exactly like the realtime gateway does for a page subscription, so membership, permission, resource
/// scope, tenancy and RLS all apply. Refusals leave a security event; the reason is never sent back.
/// </summary>
public sealed class CollabSessionAuthorizer : ICollabSessionAuthorizer
{
    public const int MaxRecheckUsers = 200;
    private const int ColorCount = 12;

    private readonly IServiceScopeFactory _scopes;
    private readonly ICollabTicketService _tickets;
    private readonly ICollabTicketReplayGuard _replay;
    private readonly ICollabSettings _settings;
    private readonly ISecurityAuditSink _security;
    private readonly TimeProvider _clock;
    private readonly ILogger<CollabSessionAuthorizer> _logger;

    public CollabSessionAuthorizer(
        IServiceScopeFactory scopes,
        ICollabTicketService tickets,
        ICollabTicketReplayGuard replay,
        ICollabSettings settings,
        ISecurityAuditSink security,
        TimeProvider clock,
        ILogger<CollabSessionAuthorizer> logger)
    {
        _scopes = scopes;
        _tickets = tickets;
        _replay = replay;
        _settings = settings;
        _security = security;
        _clock = clock;
        _logger = logger;
    }

    public async Task<CollabAuthorizeResponse?> AuthorizeAsync(string ticket, CancellationToken cancellationToken)
    {
        if (!_settings.Enabled) return null;

        var verified = _tickets.Verify(ticket);
        if (verified is null)
        {
            await DenyAsync(null, null, "ticket-invalid", cancellationToken);
            return null;
        }

        // Single use: only the first authorize call of a ticket id gets past here.
        if (!await _replay.TryConsumeAsync(verified.Jti, cancellationToken))
        {
            await DenyAsync(verified.UserId, verified.PageId, "ticket-replayed", cancellationToken);
            return null;
        }

        try
        {
            await using var scope = _scopes.CreateAsyncScope();
            PrepareScope(scope.ServiceProvider, verified.UserId, verified.DisplayName);
            var result = await scope.ServiceProvider.GetRequiredService<ISender>().Send(
                new AuthorizeCollabSessionCommand(verified.PageId, verified.Epoch, verified.SchemaVersion, verified.Mode),
                cancellationToken);
            if (result is not { Succeeded: true, Data: { } access } ||
                access.PageId != verified.PageId || access.WorkspaceId != verified.WorkspaceId || access.AccountId != verified.AccountId)
            {
                await DenyAsync(verified.UserId, verified.PageId, "access-refused", cancellationToken);
                return null;
            }

            return new CollabAuthorizeResponse(
                access.PageId, verified.UserId, access.AccountId, access.WorkspaceId, access.Mode, access.Epoch,
                verified.DisplayName, ColorOf(verified.UserId), access.SchemaVersion);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex) when (ex is ForbiddenException or NotFoundException or UnauthorizedException)
        {
            await DenyAsync(verified.UserId, verified.PageId, "access-refused", cancellationToken);
            return null;
        }
        catch (Exception ex)
        {
            // Fail closed. Only the type is logged: messages may name resources.
            _logger.LogError("Collab authorization failed for page {PageId}: {ExceptionType}", verified.PageId, ex.GetType().Name);
            return null;
        }
    }

    public async Task<CollabRecheckResponse> RecheckAsync(
        Guid pageId, IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken)
    {
        var revoked = new List<Guid>();
        var downgraded = new List<Guid>();
        int? epoch = null;
        foreach (var userId in userIds.Distinct().Take(MaxRecheckUsers))
        {
            var access = await AccessOfAsync(pageId, userId, cancellationToken);
            if (access is null) revoked.Add(userId);
            else
            {
                epoch = access.Epoch;
                if (access.Mode == CollabModes.View) downgraded.Add(userId);
            }
        }

        // The result carries every person who is not in edit mode, whatever mode they connected with: the collab
        // server compares with what each connection holds and only acts on a loss.
        foreach (var userId in revoked)
            await _security.WriteAsync(Event(userId, pageId, "Warning", "SessionRevoked", "collab-recheck"), cancellationToken);
        return new CollabRecheckResponse(revoked, downgraded, epoch);
    }

    private async Task<CollabAccess?> AccessOfAsync(Guid pageId, Guid userId, CancellationToken cancellationToken)
    {
        if (!_settings.Enabled) return null;
        try
        {
            await using var scope = _scopes.CreateAsyncScope();
            PrepareScope(scope.ServiceProvider, userId, string.Empty);
            var result = await scope.ServiceProvider.GetRequiredService<ISender>()
                .Send(new ResolveCollabAccessQuery(pageId), cancellationToken);
            return result is { Succeeded: true, Data: { } access } ? access : null;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex) when (ex is ForbiddenException or NotFoundException or UnauthorizedException)
        {
            return null;
        }
        catch (Exception ex)
        {
            // Unknown outcome: fail closed for the person (the socket closes and the client asks for a new ticket).
            _logger.LogError("Collab recheck failed for page {PageId}: {ExceptionType}", pageId, ex.GetType().Name);
            return null;
        }
    }

    private static void PrepareScope(IServiceProvider services, Guid userId, string name)
    {
        services.GetRequiredService<IExecutionContextAccessor>().SetUser(userId, string.Empty, name);
        services.GetRequiredService<ICurrentTenantContext>().SetUser(userId);
    }

    private async Task DenyAsync(Guid? userId, Guid? pageId, string reason, CancellationToken cancellationToken)
    {
        _logger.LogWarning("Collab session refused for page {PageId}: {Reason}", pageId, reason);
        await _security.WriteAsync(Event(userId, pageId, "Warning", "SessionRefused", reason), cancellationToken);
    }

    private SecurityEvent Event(Guid? userId, Guid? pageId, string severity, string outcome, string reason) => new(
        workspaceId: null,
        userId: userId,
        eventType: "ForbiddenAccess",
        severity: severity,
        outcome: outcome,
        riskScore: 40,
        ipAddress: null,
        userAgent: null,
        deviceId: null,
        sessionId: null,
        resourceType: "documents.page",
        resourceId: pageId,
        correlationId: Guid.NewGuid().ToString("N"),
        metadataJson: System.Text.Json.JsonSerializer.SerializeToDocument(new { source = "collab", reason }),
        occurredAt: _clock.GetUtcNow());

    /// <summary>A stable colour slot for a person, so the same person looks the same on every page. The palette lives in the client.</summary>
    internal static string ColorOf(Guid userId) => $"c{(int)(BitConverter.ToUInt32(userId.ToByteArray(), 0) % ColorCount)}";
}
