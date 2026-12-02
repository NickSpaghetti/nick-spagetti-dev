using Microsoft.Extensions.Options;
using NickSpaghetti.Web.Configuration;
using NickSpaghetti.Web.Models;

namespace NickSpaghetti.Web.Services;

public sealed class BackupImportStore(
    TimeProvider timeProvider,
    IOptions<BackupImportStoreOptions> options)
{
    private readonly BackupImportStoreOptions _options = options.Value;
    private readonly Lock _gate = new();
    private readonly Dictionary<string, StagedEntry> _entries = new(StringComparer.Ordinal);
    private long _totalEstimatedBytes;

    public void Save(string ownerSubject, BackupImportPreview preview)
    {
        DateTimeOffset now = timeProvider.GetUtcNow();
        long estimatedBytes = EstimateBytes(preview, _options.PerEntryOverheadBytes);

        lock (_gate)
        {
            PruneExpiredLocked(now);

            while (_entries.Count >= _options.MaxEntries
                || (_totalEstimatedBytes + estimatedBytes > _options.MaxTotalEstimatedBytes && _entries.Count > 0))
            {
                if (!EvictOldestLocked())
                {
                    break;
                }
            }

            if (_entries.Remove(preview.ImportId, out StagedEntry? replaced))
            {
                _totalEstimatedBytes = Math.Max(0, _totalEstimatedBytes - replaced.EstimatedBytes);
            }

            _entries[preview.ImportId] = new StagedEntry(ownerSubject, preview, estimatedBytes, now, now.Add(_options.EntryTtl));
            _totalEstimatedBytes += estimatedBytes;
        }
    }

    public bool TryTake(string ownerSubject, string importId, out BackupImportPreview? preview)
    {
        DateTimeOffset now = timeProvider.GetUtcNow();
        lock (_gate)
        {
            PruneExpiredLocked(now);

            if (_entries.TryGetValue(importId, out StagedEntry? entry)
                && entry.ExpiresAt > now
                && string.Equals(entry.OwnerSubject, ownerSubject, StringComparison.Ordinal))
            {
                _entries.Remove(importId);
                _totalEstimatedBytes = Math.Max(0, _totalEstimatedBytes - entry.EstimatedBytes);
                preview = entry.Preview;
                return true;
            }
        }

        preview = null;
        return false;
    }

    private void PruneExpiredLocked(DateTimeOffset now)
    {
        List<string>? expired = null;
        foreach (KeyValuePair<string, StagedEntry> pair in _entries)
        {
            if (pair.Value.ExpiresAt <= now)
            {
                expired ??= [];
                expired.Add(pair.Key);
            }
        }

        if (expired is not null)
        {
            foreach (string key in expired)
            {
                if (_entries.Remove(key, out StagedEntry? removed))
                {
                    _totalEstimatedBytes = Math.Max(0, _totalEstimatedBytes - removed.EstimatedBytes);
                }
            }
        }
    }

    private bool EvictOldestLocked()
    {
        string? oldestKey = null;
        DateTimeOffset oldestCreated = DateTimeOffset.MaxValue;
        foreach (KeyValuePair<string, StagedEntry> pair in _entries)
        {
            if (pair.Value.CreatedAt < oldestCreated)
            {
                oldestCreated = pair.Value.CreatedAt;
                oldestKey = pair.Key;
            }
        }

        if (oldestKey is not null && _entries.Remove(oldestKey, out StagedEntry? removed))
        {
            _totalEstimatedBytes = Math.Max(0, _totalEstimatedBytes - removed.EstimatedBytes);
            return true;
        }

        return false;
    }

    private static long EstimateBytes(BackupImportPreview preview, long overheadBytes)
    {
        long chars = 0;
        foreach (ImportPostPreview p in preview.Posts)
        {
            chars += (p.BodyMarkdown?.Length ?? 0) + (p.Title?.Length ?? 0) + (p.Summary?.Length ?? 0);
        }

        foreach (ImportProjectPreview p in preview.Projects)
        {
            chars += (p.DescriptionMarkdown?.Length ?? 0) + (p.Name?.Length ?? 0) + (p.Tagline?.Length ?? 0);
        }

        return (chars * sizeof(char)) + overheadBytes;
    }

    private sealed record StagedEntry(
        string OwnerSubject,
        BackupImportPreview Preview,
        long EstimatedBytes,
        DateTimeOffset CreatedAt,
        DateTimeOffset ExpiresAt);
}
