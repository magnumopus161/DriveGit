namespace DriveGit.Core;

/// <summary>Outcome of one push or pull; the other direction's list stays empty.</summary>
public sealed record SyncResult(
    IReadOnlyList<string> Uploaded,
    IReadOnlyList<string> Downloaded,
    int Skipped);

public enum SyncDirection
{
    Push,
    Pull,
}

/// <summary>One transferred file during a push or pull, with its position in the transfer plan.</summary>
public sealed record SyncProgress(SyncDirection Direction, string RelativePath, int Current, int Total);

/// <summary>
/// Pushes and pulls <c>.drivegit/</c> contents (objects, commits, index, refs)
/// through an <see cref="IRemoteStore"/>. <c>config.json</c> is machine-local
/// and is never transferred in either direction. The working tree is never
/// touched. Immutable paths (<c>objects/</c>, <c>commits/</c>) are skipped when
/// present; mutable paths (<c>index.json</c>, <c>refs/</c>) are compared by content.
/// The transfer plan is computed first so progress can report a known total.
/// </summary>
public sealed class SyncService
{
    private readonly IRemoteStore _remote;

    public SyncService(IRemoteStore remote)
    {
        ArgumentNullException.ThrowIfNull(remote);
        _remote = remote;
    }

    public async Task<SyncResult> PushAsync(
        string repositoryDirectory,
        IProgress<SyncProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(repositoryDirectory);
        var driveGitDir = Path.Combine(Path.GetFullPath(repositoryDirectory), ".drivegit");
        var remoteByPath = (await _remote.ListAsync(cancellationToken))
            .ToDictionary(e => e.RelativePath, StringComparer.Ordinal);

        var toUpload = new List<string>();
        var skipped = 0;
        foreach (var (relativePath, fullPath) in EnumerateDriveGitFiles(driveGitDir))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (remoteByPath.ContainsKey(relativePath))
            {
                if (IsImmutable(relativePath))
                {
                    skipped++;
                    continue;
                }

                var remoteContent = await _remote.DownloadAsync(relativePath, cancellationToken);
                if (remoteContent is not null && remoteContent.SequenceEqual(File.ReadAllBytes(fullPath)))
                {
                    skipped++;
                    continue;
                }
            }

            toUpload.Add(relativePath);
        }

        var uploaded = new List<string>();
        for (var i = 0; i < toUpload.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var relativePath = toUpload[i];
            var fullPath = Path.Combine(
                driveGitDir,
                relativePath.Replace('/', Path.DirectorySeparatorChar));
            await _remote.UploadAsync(relativePath, File.ReadAllBytes(fullPath), cancellationToken);
            uploaded.Add(relativePath);
            progress?.Report(new SyncProgress(SyncDirection.Push, relativePath, i + 1, toUpload.Count));
        }

        return new SyncResult(uploaded, [], skipped);
    }

    public async Task<SyncResult> PullAsync(
        string repositoryDirectory,
        IProgress<SyncProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(repositoryDirectory);
        var driveGitDir = Path.Combine(Path.GetFullPath(repositoryDirectory), ".drivegit");
        Directory.CreateDirectory(Path.Combine(driveGitDir, "objects"));
        Directory.CreateDirectory(Path.Combine(driveGitDir, "commits"));
        Directory.CreateDirectory(Path.Combine(driveGitDir, "refs", "branches"));

        var remoteEntries = (await _remote.ListAsync(cancellationToken))
            .Where(e => e.RelativePath != "config.json" && e.RelativePath != "mirror.json")
            .OrderBy(e => WritePriority(e.RelativePath))
            .ThenBy(e => e.RelativePath, StringComparer.Ordinal)
            .ToList();

        var plan = new List<(string RelativePath, byte[]? Content)>();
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

                plan.Add((entry.RelativePath, remoteContent));
                continue;
            }

            plan.Add((entry.RelativePath, null));
        }

        var downloaded = new List<string>();
        for (var i = 0; i < plan.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var (relativePath, content) = plan[i];
            content ??= await _remote.DownloadAsync(relativePath, cancellationToken);
            if (content is null)
            {
                continue;
            }

            var localPath = Path.Combine(
                driveGitDir,
                relativePath.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(localPath)!);
            File.WriteAllBytes(localPath, content);
            downloaded.Add(relativePath);
            progress?.Report(new SyncProgress(SyncDirection.Pull, relativePath, i + 1, plan.Count));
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
            .Where(f => f.RelativePath != "config.json" && f.RelativePath != "mirror.json")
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
