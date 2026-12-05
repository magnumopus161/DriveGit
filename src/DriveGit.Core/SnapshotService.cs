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

        var branch = File.ReadAllText(Path.Combine(driveGitDir, "HEAD")).Trim();
        if (string.IsNullOrWhiteSpace(branch))
        {
            throw new InvalidOperationException("HEAD does not contain a branch name.");
        }

        var refPath = Path.Combine(driveGitDir, "refs", "branches", branch);
        string? parent = File.Exists(refPath) ? File.ReadAllText(refPath).Trim() : null;
        if (string.IsNullOrWhiteSpace(parent))
        {
            parent = null;
        }

        var timestamp = DateTimeOffset.UtcNow;
        var effectiveMessage = string.IsNullOrWhiteSpace(message)
            ? $"Snapshot {timestamp:yyyy-MM-dd HH:mm:ss} UTC"
            : message;

        var entries = new Dictionary<string, string>();
        foreach (var (relativePath, fullPath) in EnumerateWorkingFiles(root))
        {
            entries[relativePath] = _store.Store(File.ReadAllBytes(fullPath));
        }

        var canonical = JsonSerializer.Serialize(new { parent, branch, timestamp, message = effectiveMessage, entries });
        var id = ObjectStore.ComputeHash(Encoding.UTF8.GetBytes(canonical));
        var manifest = new CommitManifest(id, parent, branch, timestamp, effectiveMessage, entries);

        var commitsDir = Path.Combine(driveGitDir, "commits");
        Directory.CreateDirectory(commitsDir);
        File.WriteAllText(
            Path.Combine(commitsDir, id + ".json"),
            JsonSerializer.Serialize(new { id, parent, branch, timestamp, message = effectiveMessage, entries }) + Environment.NewLine);

        Directory.CreateDirectory(Path.GetDirectoryName(refPath)!);
        File.WriteAllText(refPath, id + Environment.NewLine);
        File.WriteAllText(
            Path.Combine(driveGitDir, "index.json"),
            JsonSerializer.Serialize(new { branch, head = id, entries }) + Environment.NewLine);

        return manifest;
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
