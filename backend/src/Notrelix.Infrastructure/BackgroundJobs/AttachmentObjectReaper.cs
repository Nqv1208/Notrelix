using Notrelix.Infrastructure.Storage;
using Notrelix.Application.Features.Collaboration.Attachments.Services;

namespace Notrelix.Infrastructure.BackgroundJobs;

internal sealed record AttachmentReaperResult(int PurgeClaimed, int Purged, int OrphansDeleted, bool SweepSkipped);

/// <summary>
/// One reaper pass over attachment objects. (1) Purges the objects of stored-file attachments
/// soft-deleted longer than the retention, marking the row purged after the object is gone.
/// (2) Removes orphan objects: attachment objects older than the grace period (by the provider's
/// last-modified time, never by request state) that no attachment row references, which covers
/// the unknown-commit-outcome case the request-time compensation deliberately leaves behind.
/// Both steps are idempotent and retry safe; a failure on one object is logged and does not stop
/// the batch, and the object is retried by the next pass.
///
/// <para>Tenant scope: none. It runs as the worker login, deletes only keys inside the tenant layout of the row it
/// belongs to, and never reads tenant content. Batch bound: <c>AttachmentRetentionOptions.BatchSize</c> per store call.
/// Occurrence identity: none is needed, because each pass is idempotent and the store claims rows with SKIP LOCKED and
/// elects one orphan sweeper by an advisory lock, so two instances never process the same object at once. Run record:
/// one "pass finished" log entry with the counts, written even when they are all zero.</para>
/// </summary>
internal sealed class AttachmentObjectReaper
{
    private readonly IAttachmentReaperStore _store;
    private readonly IStorageService _storage;
    private readonly IDateTimeProvider _clock;
    private readonly AttachmentRetentionOptions _options;
    private readonly ILogger<AttachmentObjectReaper> _logger;

    public AttachmentObjectReaper(
        IAttachmentReaperStore store,
        IStorageService storage,
        IDateTimeProvider clock,
        IOptions<AttachmentRetentionOptions> options,
        ILogger<AttachmentObjectReaper> logger)
    {
        _store = store;
        _storage = storage;
        _clock = clock;
        _options = options.Value;
        _logger = logger;
    }

    public async Task<AttachmentReaperResult> RunOnceAsync(CancellationToken cancellationToken)
    {
        var now = _clock.UtcNow;
        var expired = await ExpirePendingUploadsAsync(now, cancellationToken);
        var (claimed, purged) = await PurgeDeletedAsync(now, cancellationToken);
        var (orphans, skipped) = await SweepOrphansAsync(now, cancellationToken);
        _logger.LogInformation(
            "Attachment object reaper pass finished: {Expired} expired pending uploads removed, {Claimed} purge candidates claimed, {Purged} purged-file objects removed, {Orphans} orphan objects removed, orphan sweep skipped {Skipped}",
            expired, claimed, purged, orphans, skipped);

        return new AttachmentReaperResult(claimed, purged, orphans, skipped);
    }

    /// <summary>
    /// Removes the pending two-step uploads whose window closed without a commit, with their objects. Each batch
    /// is one store transaction; a short batch ends the pass, as the purge does.
    /// </summary>
    private async Task<int> ExpirePendingUploadsAsync(DateTimeOffset now, CancellationToken ct)
    {
        var total = 0;
        while (!ct.IsCancellationRequested)
        {
            var removed = await _store.ExpirePendingUploadsAsync(
                now,
                _options.BatchSize,
                async (key, token) =>
                {
                    // Defence in depth: only attachment objects of the tenant layout are deleted by this pass.
                    if (!AttachmentStorageKey.IsAttachmentKey(key))
                    {
                        _logger.LogError("A pending upload has a storage key outside the attachment layout; it is left for review.");
                        return false;
                    }

                    await _storage.DeleteAsync(key, token);
                    return true;
                },
                ct);
            total += removed;
            if (removed < _options.BatchSize)
            {
                break;
            }
        }

        return total;
    }

    private async Task<(int Claimed, int Purged)> PurgeDeletedAsync(DateTimeOffset now, CancellationToken ct)
    {
        var cutoff = now - _options.DeletedFileRetention;
        var totalClaimed = 0;
        var totalPurged = 0;

        while (!ct.IsCancellationRequested)
        {
            var batch = await _store.PurgeDeletedAsync(cutoff, _options.BatchSize, now, DeletePurgeObjectAsync, ct);
            totalClaimed += batch.Claimed;
            totalPurged += batch.Purged;

            // Continue only while whole batches were purged; a short or failing batch ends the pass
            // (failed rows are retried by the next pass instead of being re-claimed in a tight loop).
            if (batch.Purged < _options.BatchSize)
            {
                break;
            }
        }

        return (totalClaimed, totalPurged);
    }

    private async Task<bool> DeletePurgeObjectAsync(AttachmentPurgeCandidate candidate, CancellationToken ct)
    {
        // Defence in depth: the row decides the key, so never delete outside the tenant prefix of the row.
        if (!AttachmentStorageKey.BelongsTo(candidate.StorageKey, candidate.AccountId, candidate.WorkspaceId))
        {
            _logger.LogWarning(
                "Attachment {AttachmentId} has a storage key outside its tenant prefix; object not purged",
                candidate.AttachmentId);
            return false;
        }

        try
        {
            await _storage.DeleteAsync(candidate.StorageKey, ct);
            return true;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Purging the object of attachment {AttachmentId} failed; it is retried next pass", candidate.AttachmentId);
            return false;
        }
    }

    private async Task<(int Deleted, bool Skipped)> SweepOrphansAsync(DateTimeOffset now, CancellationToken ct)
    {
        var cutoff = now - _options.OrphanGracePeriod;
        var chunk = new List<string>(_options.BatchSize);
        var deleted = 0;

        async Task<bool> FlushAsync()
        {
            if (chunk.Count == 0)
            {
                return true;
            }

            var result = await _store.DeleteUnreferencedAsync(chunk.ToArray(), DeleteOrphanObjectAsync, ct);
            chunk.Clear();
            if (result is null)
            {
                return false; // another instance holds the sweep claim
            }

            deleted += result.Value;
            return true;
        }

        await foreach (var info in _storage.ListAsync(string.Empty, ct))
        {
            if (!AttachmentStorageKey.IsAttachmentKey(info.Key) || info.LastModified >= cutoff)
            {
                continue; // not an attachment object, or younger than the grace period (possibly in flight)
            }

            chunk.Add(info.Key);
            if (chunk.Count >= _options.BatchSize && !await FlushAsync())
            {
                return (deleted, true);
            }
        }

        return await FlushAsync() ? (deleted, false) : (deleted, true);
    }

    private async Task<bool> DeleteOrphanObjectAsync(string key, CancellationToken ct)
    {
        try
        {
            // The listing may predate another instance's chunk or a purge that already removed the
            // object; re-checking under the sweep claim keeps every object deleted exactly once.
            await using (var existing = await _storage.OpenReadAsync(key, ct))
            {
                if (existing is null)
                {
                    return false;
                }
            }

            await _storage.DeleteAsync(key, ct);
            return true;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Removing an orphan attachment object failed; it is retried next pass");
            return false;
        }
    }
}
