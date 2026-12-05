namespace DriveGit.Core;

/// <summary>Path-level difference between two snapshots, from the first to the second.</summary>
public sealed record SnapshotDiff(
    IReadOnlyList<string> Added,
    IReadOnlyList<string> Removed,
    IReadOnlyList<string> Changed,
    int UnchangedCount);

/// <summary>
/// Compares two commit manifests by entry path and object hash. Content-level
/// diffing is out of scope for this service.
/// </summary>
public sealed class DiffService
{
    private readonly HistoryService _history;

    public DiffService(HistoryService history)
    {
        ArgumentNullException.ThrowIfNull(history);
        _history = history;
    }

    public SnapshotDiff Compare(string repositoryDirectory, string fromId, string toId)
    {
        ArgumentNullException.ThrowIfNull(repositoryDirectory);
        var from = _history.Load(repositoryDirectory, fromId);
        var to = _history.Load(repositoryDirectory, toId);

        var added = to.Entries.Keys
            .Where(k => !from.Entries.ContainsKey(k))
            .OrderBy(k => k, StringComparer.Ordinal)
            .ToList();
        var removed = from.Entries.Keys
            .Where(k => !to.Entries.ContainsKey(k))
            .OrderBy(k => k, StringComparer.Ordinal)
            .ToList();
        var changed = from.Entries
            .Where(p => to.Entries.TryGetValue(p.Key, out var hash) && hash != p.Value)
            .Select(p => p.Key)
            .OrderBy(k => k, StringComparer.Ordinal)
            .ToList();
        var unchanged = from.Entries
            .Count(p => to.Entries.TryGetValue(p.Key, out var hash) && hash == p.Value);

        return new SnapshotDiff(added, removed, changed, unchanged);
    }
}
