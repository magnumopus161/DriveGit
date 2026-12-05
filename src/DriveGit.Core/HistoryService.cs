using System.Text.Json;

namespace DriveGit.Core;

/// <summary>
/// Reads commit history: loads manifests from <c>.drivegit/commits/</c> and
/// follows the parent chain from the current branch ref, newest first.
/// </summary>
public sealed class HistoryService
{
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    public IReadOnlyList<CommitManifest> List(string repositoryDirectory)
    {
        ArgumentNullException.ThrowIfNull(repositoryDirectory);
        var root = Path.GetFullPath(repositoryDirectory);
        var driveGitDir = Path.Combine(root, ".drivegit");

        var branch = File.ReadAllText(Path.Combine(driveGitDir, "HEAD")).Trim();
        if (string.IsNullOrWhiteSpace(branch))
        {
            throw new InvalidOperationException("HEAD does not contain a branch name.");
        }

        var result = new List<CommitManifest>();
        var visited = new HashSet<string>(StringComparer.Ordinal);
        var current = ReadRef(driveGitDir, branch);
        while (!string.IsNullOrWhiteSpace(current))
        {
            if (!visited.Add(current))
            {
                throw new InvalidOperationException($"Corrupt history: commit {current} appears twice.");
            }

            var manifest = LoadFromDriveGitDir(driveGitDir, current);
            result.Add(manifest);
            current = manifest.Parent;
        }

        return result;
    }

    public CommitManifest Load(string repositoryDirectory, string commitId)
    {
        ArgumentNullException.ThrowIfNull(repositoryDirectory);
        var root = Path.GetFullPath(repositoryDirectory);
        return LoadFromDriveGitDir(Path.Combine(root, ".drivegit"), commitId);
    }

    internal static CommitManifest LoadFromDriveGitDir(string driveGitDir, string commitId)
    {
        var normalized = ObjectStore.NormalizeHash(commitId);
        var path = Path.Combine(driveGitDir, "commits", normalized + ".json");
        var manifest = JsonSerializer.Deserialize<CommitManifest>(File.ReadAllText(path), JsonOptions);
        return manifest ?? throw new InvalidOperationException($"Corrupt commit manifest: {normalized}");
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
