using System.Text;
using System.Text.Json;

namespace DriveGit.Core;

/// <summary>
/// Mirrors the committed tree of HEAD onto the remote root as plain files with
/// their real names, so a human opening the remote (e.g. Google Drive) sees the
/// project like a repository browser. The mirror state (path → hash) is kept in
/// <c>.drivegit/mirror.json</c> on the remote itself and is excluded from sync.
/// </summary>
public sealed class TreeMirrorService
{
    public const string MirrorManifestPath = ".drivegit/mirror.json";

    public async Task<int> MirrorAsync(
        string repositoryDirectory,
        IRemoteStore remote,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(repositoryDirectory);
        ArgumentNullException.ThrowIfNull(remote);
        var root = Path.GetFullPath(repositoryDirectory);
        var driveGitDir = Path.Combine(root, ".drivegit");

        var branch = File.ReadAllText(Path.Combine(driveGitDir, "HEAD")).Trim();
        if (string.IsNullOrWhiteSpace(branch))
        {
            throw new InvalidOperationException("HEAD does not contain a branch name.");
        }

        var refPath = Path.Combine(driveGitDir, "refs", "branches", branch);
        var commitId = File.Exists(refPath) ? File.ReadAllText(refPath).Trim() : string.Empty;
        if (commitId.Length == 0)
        {
            return 0;
        }

        var manifest = new HistoryService().Load(root, commitId);
        var store = new ObjectStore(Path.Combine(driveGitDir, "objects"));
        var previous = await LoadMirrorManifestAsync(remote, cancellationToken);

        var updated = 0;
        foreach (var (relativePath, hash) in manifest.Entries.OrderBy(e => e.Key, StringComparer.Ordinal))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (previous.TryGetValue(relativePath, out var oldHash) && oldHash == hash)
            {
                continue;
            }

            await remote.UploadAsync(relativePath, store.Read(hash), cancellationToken);
            updated++;
        }

        foreach (var stalePath in previous.Keys
            .Where(p => !manifest.Entries.ContainsKey(p))
            .OrderBy(p => p, StringComparer.Ordinal))
        {
            cancellationToken.ThrowIfCancellationRequested();
            await remote.DeleteAsync(stalePath, cancellationToken);
        }

        var mirrorJson = JsonSerializer.Serialize(new { entries = manifest.Entries });
        await remote.UploadAsync(MirrorManifestPath, Encoding.UTF8.GetBytes(mirrorJson), cancellationToken);
        return updated;
    }

    private static async Task<IReadOnlyDictionary<string, string>> LoadMirrorManifestAsync(
        IRemoteStore remote,
        CancellationToken cancellationToken)
    {
        var content = await remote.DownloadAsync(MirrorManifestPath, cancellationToken);
        if (content is null)
        {
            return new Dictionary<string, string>();
        }

        using var document = JsonDocument.Parse(content);
        var entries = new Dictionary<string, string>(StringComparer.Ordinal);
        if (document.RootElement.TryGetProperty("entries", out var entriesElement)
            && entriesElement.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in entriesElement.EnumerateObject())
            {
                if (property.Value.ValueKind == JsonValueKind.String)
                {
                    entries[property.Name] = property.Value.GetString()!;
                }
            }
        }

        return entries;
    }
}
