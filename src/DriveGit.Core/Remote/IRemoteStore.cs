namespace DriveGit.Core;

/// <summary>One file held by a remote store, addressed by a <c>/</c>-separated relative path.</summary>
public sealed record RemoteEntry(string RelativePath, long Size, string? Hash);

/// <summary>
/// Minimal remote file storage used by sync. Paths are relative and
/// <c>/</c>-separated; implementations map them onto their backend.
/// </summary>
public interface IRemoteStore
{
    Task<IReadOnlyList<RemoteEntry>> ListAsync(CancellationToken cancellationToken = default);

    Task UploadAsync(string relativePath, byte[] content, CancellationToken cancellationToken = default);

    Task<byte[]?> DownloadAsync(string relativePath, CancellationToken cancellationToken = default);

    Task DeleteAsync(string relativePath, CancellationToken cancellationToken = default);
}
