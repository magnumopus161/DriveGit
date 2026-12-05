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

    /// <summary>Resolve a full snapshot id or a unique hex prefix (minimum 4 characters) to a full id.</summary>
    public string ResolveId(string repositoryDirectory, string idPrefix)
    {
        ArgumentNullException.ThrowIfNull(repositoryDirectory);
        ArgumentNullException.ThrowIfNull(idPrefix);
        var normalized = idPrefix.Trim().ToLowerInvariant();
        if (normalized.Length < 4 || !normalized.All(char.IsAsciiHexDigit))
        {
            throw new ArgumentException("Snapshot id prefix must be at least 4 hexadecimal characters.", nameof(idPrefix));
        }

        var root = Path.GetFullPath(repositoryDirectory);
        var commitsDir = Path.Combine(root, ".drivegit", "commits");
        var candidates = Directory.EnumerateFiles(commitsDir, normalized + "*.json")
            .Select(p => Path.GetFileNameWithoutExtension(p))
            .Where(id => id.StartsWith(normalized, StringComparison.Ordinal))
            .ToList();
        return candidates.Count switch
        {
            1 => candidates[0],
            0 => throw new InvalidOperationException($"No snapshot matches '{normalized}'."),
            _ => throw new InvalidOperationException($"Ambiguous snapshot prefix '{normalized}' matches {candidates.Count} snapshots."),
        };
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
