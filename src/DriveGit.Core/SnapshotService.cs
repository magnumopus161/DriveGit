using System.Text;
using System.Text.Json;

namespace DriveGit.Core;

/// <summary>
/// Creates a local snapshot of a repository working tree: every file outside
/// <c>.drivegit/</c> is stored in the <see cref="ObjectStore"/>, then a commit
/// manifest, the branch ref, and <c>index.json</c> are updated.
/// </summary>
public sealed class SnapshotService
{
    private readonly ObjectStore _store;

    public SnapshotService(ObjectStore store)
    {
        ArgumentNullException.ThrowIfNull(store);
        _store = store;
    }

    public CommitManifest Save(string repositoryDirectory, string message)
    {
        ArgumentNullException.ThrowIfNull(repositoryDirectory);
        var root = Path.GetFullPath(repositoryDirectory);
        var driveGitDir = Path.Combine(root, ".drivegit");

        var branch = ReadBranch(driveGitDir);
        var parent = ReadParent(driveGitDir, branch);

        var entries = new Dictionary<string, string>();
        foreach (var (relativePath, fullPath) in EnumerateWorkingFiles(root))
        {
            entries[relativePath] = _store.Store(File.ReadAllBytes(fullPath));
        }

        return WriteCommit(driveGitDir, branch, parent, message, entries);
    }

    /// <summary>Create a commit from the entries currently staged in the index.</summary>
    public CommitManifest CommitStaged(string repositoryDirectory, string message)
    {
        ArgumentNullException.ThrowIfNull(repositoryDirectory);
        var root = Path.GetFullPath(repositoryDirectory);
        var driveGitDir = Path.Combine(root, ".drivegit");
        var branch = ReadBranch(driveGitDir);
        var parent = ReadParent(driveGitDir, branch);
        var index = RepositoryIndex.Load(driveGitDir);
        if (index.Staged.Count == 0)
        {
            throw new InvalidOperationException("Nothing staged to commit. Run 'drivegit add' first.");
        }

        var entries = new Dictionary<string, string>(
            index.Staged.OrderBy(kv => kv.Key, StringComparer.Ordinal),
            StringComparer.Ordinal);
        return WriteCommit(driveGitDir, branch, parent, message, entries);
    }

    private CommitManifest WriteCommit(
        string driveGitDir,
        string branch,
        string? parent,
        string message,
        IReadOnlyDictionary<string, string> entries)
    {
        var timestamp = DateTimeOffset.UtcNow;
        var effectiveMessage = string.IsNullOrWhiteSpace(message)
            ? $"Snapshot {timestamp:yyyy-MM-dd HH:mm:ss} UTC"
            : message;

        var canonical = JsonSerializer.Serialize(new { parent, branch, timestamp, message = effectiveMessage, entries });
        var id = ObjectStore.ComputeHash(Encoding.UTF8.GetBytes(canonical));
        var manifest = new CommitManifest(id, parent, branch, timestamp, effectiveMessage, entries);

        var commitsDir = Path.Combine(driveGitDir, "commits");
        Directory.CreateDirectory(commitsDir);
        File.WriteAllText(
            Path.Combine(commitsDir, id + ".json"),
            JsonSerializer.Serialize(new { id, parent, branch, timestamp, message = effectiveMessage, entries }) + Environment.NewLine);

        var refPath = Path.Combine(driveGitDir, "refs", "branches", branch);
        Directory.CreateDirectory(Path.GetDirectoryName(refPath)!);
        File.WriteAllText(refPath, id + Environment.NewLine);
        new RepositoryIndex(branch, id, entries).Save(driveGitDir);

        return manifest;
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

    private static string? ReadParent(string driveGitDir, string branch)
    {
        var refPath = Path.Combine(driveGitDir, "refs", "branches", branch);
        if (!File.Exists(refPath))
        {
            return null;
        }

        var value = File.ReadAllText(refPath).Trim();
        return string.IsNullOrWhiteSpace(value) ? null : value;
    }

    internal static IEnumerable<(string RelativePath, string FullPath)> EnumerateWorkingFiles(string root)
    {
        var files = new List<(string RelativePath, string FullPath)>();
        foreach (var fullPath in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
        {
            var relativePath = Path.GetRelativePath(root, fullPath)
                .Replace(Path.DirectorySeparatorChar, '/');
            if (Path.DirectorySeparatorChar != Path.AltDirectorySeparatorChar)
            {
                relativePath = relativePath.Replace(Path.AltDirectorySeparatorChar, '/');
            }

            if (relativePath == ".drivegit" || relativePath.StartsWith(".drivegit/", StringComparison.Ordinal))
            {
                continue;
            }

            files.Add((relativePath, fullPath));
        }

        files.Sort((a, b) => StringComparer.Ordinal.Compare(a.RelativePath, b.RelativePath));
        return files;
    }
}
