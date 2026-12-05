namespace DriveGit.Core;

/// <summary>
/// Stages working-tree files into the index: hashing their content into the
/// <see cref="ObjectStore"/> and recording path → hash in
/// <c>.drivegit/index.json</c>. Staging <c>.</c> replaces the staged set with
/// the current working tree, so deletions are staged too.
/// </summary>
public sealed class StagingService
{
    private readonly ObjectStore _store;

    public StagingService(ObjectStore store)
    {
        ArgumentNullException.ThrowIfNull(store);
        _store = store;
    }

    public IReadOnlyDictionary<string, string> Stage(string repositoryDirectory, IEnumerable<string> paths)
    {
        ArgumentNullException.ThrowIfNull(repositoryDirectory);
        ArgumentNullException.ThrowIfNull(paths);
        var pathList = paths.ToList();
        if (pathList.Count == 0)
        {
            throw new ArgumentException("At least one path is required.", nameof(paths));
        }

        var root = Path.GetFullPath(repositoryDirectory);
        var driveGitDir = Path.Combine(root, ".drivegit");
        var branch = ReadBranch(driveGitDir);
        var index = RepositoryIndex.Load(driveGitDir);
        var staged = new Dictionary<string, string>(index.Staged, StringComparer.Ordinal);

        foreach (var input in pathList)
        {
            if (IsRepositoryRootInput(root, input))
            {
                staged.Clear();
                foreach (var (relativePath, fullPath) in SnapshotService.EnumerateWorkingFiles(root))
                {
                    staged[relativePath] = _store.Store(File.ReadAllBytes(fullPath));
                }

                continue;
            }

            foreach (var (relativePath, fullPath) in EnumerateInputFiles(root, input))
            {
                staged[relativePath] = _store.Store(File.ReadAllBytes(fullPath));
            }
        }

        var sorted = new Dictionary<string, string>(
            staged.OrderBy(kv => kv.Key, StringComparer.Ordinal),
            StringComparer.Ordinal);
        new RepositoryIndex(branch, index.Head, sorted).Save(driveGitDir);
        return sorted;
    }

    private static bool IsRepositoryRootInput(string root, string input)
    {
        var fullInput = Path.GetFullPath(Path.IsPathRooted(input) ? input : Path.Combine(root, input));
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        return string.Equals(
            fullInput.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
            root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
            comparison);
    }

    private static List<(string RelativePath, string FullPath)> EnumerateInputFiles(string root, string input)
    {
        var fullPath = Path.GetFullPath(Path.IsPathRooted(input) ? input : Path.Combine(root, input));
        var relative = Path.GetRelativePath(root, fullPath);
        if (relative == ".."
            || relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal)
            || Path.IsPathRooted(relative))
        {
            throw new ArgumentException($"Path '{input}' is outside the repository.", nameof(input));
        }

        var normalized = relative.Replace(Path.DirectorySeparatorChar, '/');
        if (normalized == ".drivegit" || normalized.StartsWith(".drivegit/", StringComparison.Ordinal))
        {
            throw new ArgumentException($"Path '{input}' is inside '.drivegit'.", nameof(input));
        }

        if (File.Exists(fullPath))
        {
            return [(normalized, fullPath)];
        }

        if (Directory.Exists(fullPath))
        {
            return SnapshotService.EnumerateWorkingFiles(root)
                .Where(f => f.RelativePath.StartsWith(normalized + "/", StringComparison.Ordinal))
                .ToList();
        }

        throw new FileNotFoundException($"Path not found: '{input}'.", fullPath);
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
}
