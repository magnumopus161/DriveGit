namespace DriveGit.Core;

/// <summary>
/// Working-tree status: staged changes (HEAD → index) and unstaged changes
/// (index → working tree), each split into added/removed/changed paths.
/// </summary>
public sealed record RepositoryStatus(
    string Branch,
    string? Head,
    IReadOnlyList<string> StagedAdded,
    IReadOnlyList<string> StagedDeleted,
    IReadOnlyList<string> StagedModified,
    IReadOnlyList<string> UnstagedAdded,
    IReadOnlyList<string> UnstagedDeleted,
    IReadOnlyList<string> UnstagedModified)
{
    public bool IsClean =>
        StagedAdded.Count == 0 && StagedDeleted.Count == 0 && StagedModified.Count == 0
        && UnstagedAdded.Count == 0 && UnstagedDeleted.Count == 0 && UnstagedModified.Count == 0;
}

public sealed class StatusService
{
    private readonly HistoryService _history = new();

    public RepositoryStatus GetStatus(string repositoryDirectory)
    {
        ArgumentNullException.ThrowIfNull(repositoryDirectory);
        var root = Path.GetFullPath(repositoryDirectory);
        var driveGitDir = Path.Combine(root, ".drivegit");
        var branch = ReadBranch(driveGitDir);
        var headId = ReadRef(driveGitDir, branch);
        var index = RepositoryIndex.Load(driveGitDir);

        IReadOnlyDictionary<string, string> committed = headId is null
            ? new Dictionary<string, string>()
            : _history.Load(root, headId).Entries;

        var working = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (relativePath, fullPath) in SnapshotService.EnumerateWorkingFiles(root))
        {
            working[relativePath] = ObjectStore.ComputeHash(File.ReadAllBytes(fullPath));
        }

        var staged = Compare(committed, index.Staged);
        var unstaged = Compare(index.Staged, working);
        return new RepositoryStatus(
            branch,
            headId,
            staged.Added,
            staged.Removed,
            staged.Changed,
            unstaged.Added,
            unstaged.Removed,
            unstaged.Changed);
    }

    private static (List<string> Added, List<string> Removed, List<string> Changed) Compare(
        IReadOnlyDictionary<string, string> from,
        IReadOnlyDictionary<string, string> to)
    {
        var added = to.Keys
            .Where(k => !from.ContainsKey(k))
            .OrderBy(k => k, StringComparer.Ordinal)
            .ToList();
        var removed = from.Keys
            .Where(k => !to.ContainsKey(k))
            .OrderBy(k => k, StringComparer.Ordinal)
            .ToList();
        var changed = from
            .Where(p => to.TryGetValue(p.Key, out var hash) && hash != p.Value)
            .Select(p => p.Key)
            .OrderBy(k => k, StringComparer.Ordinal)
            .ToList();
        return (added, removed, changed);
    }

    private static string ReadBranch(string driveGitDir)
    {
        var branch = File.ReadAllText(Path.Combine(driveGitDir, "HEAD")).Trim();
        if (string.IsNullOrWhiteSpace(branch))
        {
            throw new InvalidOperationException("HEAD does not contain a branch name.");
        }

        return branch;
    }

    private static string? ReadRef(string driveGitDir, string branch)
    {
        var refPath = Path.Combine(driveGitDir, "refs", "branches", branch);
        if (!File.Exists(refPath))
        {
            return null;
        }

        var value = File.ReadAllText(refPath).Trim();
        return string.IsNullOrWhiteSpace(value) ? null : value;
    }
}
