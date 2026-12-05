namespace DriveGit.Core;

/// <summary>Outcome of one push or pull; the other direction's list stays empty.</summary>
public sealed record SyncResult(
    IReadOnlyList<string> Uploaded,
    IReadOnlyList<string> Downloaded,
    int Skipped);

/// <summary>
/// Pushes and pulls <c>.drivegit/</c> contents (objects, commits, index, refs)
/// through an <see cref="IRemoteStore"/>. <c>config.json</c> is machine-local
/// and is never transferred in either direction. The working tree is never
/// touched. Immutable paths (<c>objects/</c>, <c>commits/</c>) are skipped when
/// present; mutable paths (<c>index.json</c>, <c>refs/</c>) are compared by content.
/// </summary>
public sealed class SyncService
{
    private readonly IRemoteStore _remote;

    public SyncService(IRemoteStore remote)
    {
        ArgumentNullException.ThrowIfNull(remote);
        _remote = remote;
    }

    public async Task<SyncResult> PushAsync(string repositoryDirectory, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(repositoryDirectory);
        var driveGitDir = Path.Combine(Path.GetFullPath(repositoryDirectory), ".drivegit");
        var remoteByPath = (await _remote.ListAsync(cancellationToken))
            .ToDictionary(e => e.RelativePath, StringComparer.Ordinal);

        var uploaded = new List<string>();
        var skipped = 0;
        foreach (var (relativePath, fullPath) in EnumerateDriveGitFiles(driveGitDir))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var content = File.ReadAllBytes(fullPath);
            if (remoteByPath.ContainsKey(relativePath))
            {
                if (IsImmutable(relativePath))
                {
                    skipped++;
                    continue;
                }

                var remoteContent = await _remote.DownloadAsync(relativePath, cancellationToken);
                if (remoteContent is not null && remoteContent.SequenceEqual(content))
                {
                    skipped++;
                    continue;
                }
            }

            await _remote.UploadAsync(relativePath, content, cancellationToken);
            uploaded.Add(relativePath);
        }

        return new SyncResult(uploaded, [], skipped);
    }

    public async Task<SyncResult> PullAsync(string repositoryDirectory, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(repositoryDirectory);
        var driveGitDir = Path.Combine(Path.GetFullPath(repositoryDirectory), ".drivegit");
        Directory.CreateDirectory(Path.Combine(driveGitDir, "objects"));
        Directory.CreateDirectory(Path.Combine(driveGitDir, "commits"));
        Directory.CreateDirectory(Path.Combine(driveGitDir, "refs", "branches"));

        var remoteEntries = (await _remote.ListAsync(cancellationToken))
            .Where(e => e.RelativePath != "config.json")
            .OrderBy(e => WritePriority(e.RelativePath))
            .ThenBy(e => e.RelativePath, StringComparer.Ordinal)
            .ToList();

        var downloaded = new List<string>();
        var skipped = 0;
        foreach (var entry in remoteEntries)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var localPath = Path.Combine(
                driveGitDir,
                entry.RelativePath.Replace('/', Path.DirectorySeparatorChar));
            if (File.Exists(localPath))
            {
                if (IsImmutable(entry.RelativePath))
                {
                    skipped++;
                    continue;
                }

                var remoteContent = await _remote.DownloadAsync(entry.RelativePath, cancellationToken);
                if (remoteContent is null || remoteContent.SequenceEqual(File.ReadAllBytes(localPath)))
                {
                    skipped++;
                    continue;
                }

                File.WriteAllBytes(localPath, remoteContent);
                downloaded.Add(entry.RelativePath);
                continue;
            }

            var content = await _remote.DownloadAsync(entry.RelativePath, cancellationToken);
            if (content is null)
            {
                continue;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(localPath)!);
            File.WriteAllBytes(localPath, content);
            downloaded.Add(entry.RelativePath);
        }

        return new SyncResult([], downloaded, skipped);
    }

    private static List<(string RelativePath, string FullPath)> EnumerateDriveGitFiles(string driveGitDir)
    {
        if (!Directory.Exists(driveGitDir))
        {
            return [];
        }

        return Directory.EnumerateFiles(driveGitDir, "*", SearchOption.AllDirectories)
            .Select(fullPath => (
                RelativePath: Path.GetRelativePath(driveGitDir, fullPath)
                    .Replace(Path.DirectorySeparatorChar, '/')
                    .Replace(Path.AltDirectorySeparatorChar, '/'),
                FullPath: fullPath))
            .Where(f => f.RelativePath != "config.json")
            .OrderBy(f => WritePriority(f.RelativePath))
            .ThenBy(f => f.RelativePath, StringComparer.Ordinal)
            .ToList();
    }

    private static bool IsImmutable(string relativePath) =>
        relativePath.StartsWith("objects/", StringComparison.Ordinal)
        || relativePath.StartsWith("commits/", StringComparison.Ordinal);

    private static int WritePriority(string relativePath) => relativePath switch
    {
        _ when relativePath.StartsWith("objects/", StringComparison.Ordinal) => 0,
        _ when relativePath.StartsWith("commits/", StringComparison.Ordinal) => 1,
        "index.json" => 2,
        _ when relativePath.StartsWith("refs/", StringComparison.Ordinal) => 3,
        _ => 4,
    };
}
