namespace DriveGit.Core;

/// <summary>
/// <see cref="IRemoteStore"/> backed by a plain local folder. Used as the
/// development/test fake for the Google Drive implementation.
/// </summary>
public sealed class LocalFolderRemoteStore : IRemoteStore
{
    private readonly string _rootDirectory;

    public LocalFolderRemoteStore(string rootDirectory)
    {
        ArgumentNullException.ThrowIfNull(rootDirectory);
        _rootDirectory = Path.GetFullPath(rootDirectory);
    }

    public Task<IReadOnlyList<RemoteEntry>> ListAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!Directory.Exists(_rootDirectory))
        {
            return Task.FromResult<IReadOnlyList<RemoteEntry>>([]);
        }

        var entries = Directory.EnumerateFiles(_rootDirectory, "*", SearchOption.AllDirectories)
            .Select(fullPath =>
            {
                var content = File.ReadAllBytes(fullPath);
                return new RemoteEntry(
                    ToRelativePath(fullPath),
                    content.LongLength,
                    ObjectStore.ComputeHash(content));
            })
            .OrderBy(e => e.RelativePath, StringComparer.Ordinal)
            .ToList();
        return Task.FromResult<IReadOnlyList<RemoteEntry>>(entries);
    }

    public Task UploadAsync(string relativePath, byte[] content, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(content);
        cancellationToken.ThrowIfCancellationRequested();
        var destination = ToLocalPath(relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        File.WriteAllBytes(destination, content);
        return Task.CompletedTask;
    }

    public Task<byte[]?> DownloadAsync(string relativePath, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var path = ToLocalPath(relativePath);
        return Task.FromResult(File.Exists(path) ? File.ReadAllBytes(path) : null);
    }

    private string ToLocalPath(string relativePath)
    {
        ValidateRelativePath(relativePath);
        return Path.Combine(
            _rootDirectory,
            relativePath
                .Replace('/', Path.DirectorySeparatorChar)
                .Replace('\\', Path.DirectorySeparatorChar));
    }

    private string ToRelativePath(string fullPath) =>
        Path.GetRelativePath(_rootDirectory, fullPath)
            .Replace(Path.DirectorySeparatorChar, '/')
            .Replace(Path.AltDirectorySeparatorChar, '/');

    private static void ValidateRelativePath(string relativePath)
    {
        ArgumentNullException.ThrowIfNull(relativePath);
        if (string.IsNullOrWhiteSpace(relativePath) || Path.IsPathRooted(relativePath))
        {
            throw new ArgumentException("Remote path must be a non-empty relative path.", nameof(relativePath));
        }

        var segments = relativePath.Split('/', '\\');
        if (segments.Any(s => s.Length == 0 || s == "." || s == ".."))
        {
            throw new ArgumentException($"Remote path '{relativePath}' is not a valid relative path.", nameof(relativePath));
        }
    }
}
