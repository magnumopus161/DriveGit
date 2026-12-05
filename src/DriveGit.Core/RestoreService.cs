namespace DriveGit.Core;

/// <summary>
/// Restores the working tree to a committed snapshot: files changed or
/// deleted since are recreated from the object store, files added since are
/// removed, and directories left empty are pruned. The branch ref and
/// <c>index.json</c> are intentionally left untouched.
/// </summary>
public sealed class RestoreService
{
    private readonly ObjectStore _store;
    private readonly HistoryService _history;

    public RestoreService(ObjectStore store, HistoryService history)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(history);
        _store = store;
        _history = history;
    }

    public CommitManifest Restore(string repositoryDirectory, string commitId)
    {
        ArgumentNullException.ThrowIfNull(repositoryDirectory);
        var root = Path.GetFullPath(repositoryDirectory);
        var driveGitDir = Path.Combine(root, ".drivegit");
        var manifest = _history.Load(root, commitId);

        foreach (var path in manifest.Entries.Keys)
        {
            ValidateEntryPath(path);
        }

        foreach (var (relativePath, fullPath) in SnapshotService.EnumerateWorkingFiles(root).ToList())
        {
            if (!manifest.Entries.ContainsKey(relativePath))
            {
                File.Delete(fullPath);
            }
        }

        foreach (var (relativePath, hash) in manifest.Entries)
        {
            var destination = Path.Combine(root, relativePath.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            File.WriteAllBytes(destination, _store.Read(hash));
        }

        RemoveEmptyDirectories(root);
        return manifest;
    }

    private static void ValidateEntryPath(string relativePath)
    {
        var segments = relativePath.Split('/', '\\');
        if (Path.IsPathRooted(relativePath)
            || segments.Any(s => s.Length == 0 || s == "." || s == "..")
            || segments[0] == ".drivegit")
        {
            throw new InvalidOperationException($"Corrupt commit manifest: unsafe entry path '{relativePath}'.");
        }
    }

    private static void RemoveEmptyDirectories(string root)
    {
        var directories = Directory.EnumerateDirectories(root, "*", SearchOption.AllDirectories)
            .OrderByDescending(d => d.Length)
            .ToList();
        foreach (var directory in directories)
        {
            var relative = Path.GetRelativePath(root, directory)
                .Replace(Path.DirectorySeparatorChar, '/');
            if (relative == ".drivegit" || relative.StartsWith(".drivegit/", StringComparison.Ordinal))
            {
                continue;
            }

            if (!Directory.EnumerateFileSystemEntries(directory).Any())
            {
                Directory.Delete(directory);
            }
        }
    }
}
