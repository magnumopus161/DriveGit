using DriveGit.Core;
using Google.Apis.Drive.v3;
using Google.Apis.Upload;
using DriveFile = Google.Apis.Drive.v3.Data.File;

namespace DriveGit.Drive;

/// <summary>
/// <see cref="IRemoteStore"/> backed by one Drive folder tree that mirrors the
/// relative-path layout. Uploads use the client library's resumable media
/// upload; the content hash travels in the <c>drivegitHash</c> app property.
/// </summary>
public sealed class GoogleDriveRemoteStore : IRemoteStore
{
    private readonly DriveService _service;
    private readonly string _rootFolderId;
    private readonly Dictionary<string, string> _folderIdsByPath = new(StringComparer.Ordinal);
    private Dictionary<string, string>? _fileIdsByPath;

    public GoogleDriveRemoteStore(DriveService service, string rootFolderId)
    {
        ArgumentNullException.ThrowIfNull(service);
        ArgumentException.ThrowIfNullOrWhiteSpace(rootFolderId);
        _service = service;
        _rootFolderId = rootFolderId;
        _folderIdsByPath[""] = rootFolderId;
    }

    public async Task<IReadOnlyList<RemoteEntry>> ListAsync(CancellationToken cancellationToken = default)
    {
        var listing = await DriveLister.ListRecursiveWithIdsAsync(_service, _rootFolderId, cancellationToken);
        CacheListing(listing);
        return listing.Entries;
    }

    public async Task UploadAsync(string relativePath, byte[] content, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(content);
        RemotePathValidator.Validate(relativePath);
        var segments = relativePath.Split('/');
        var fileName = segments[^1];
        var parentPath = string.Join("/", segments[..^1]);
        var parentId = await EnsureFolderChainAsync(parentPath, cancellationToken);
        var existingId = await FindExistingFileAsync(parentId, fileName, cancellationToken);

        var metadata = new DriveFile
        {
            Name = fileName,
            MimeType = "application/octet-stream",
            AppProperties = new Dictionary<string, string>
            {
                [DrivePathMapper.HashAppProperty] = ObjectStore.ComputeHash(content),
            },
        };

        using var stream = new MemoryStream(content, writable: false);
        IUploadProgress progress;
        string? uploadedId;
        if (existingId is not null)
        {
            var updateRequest = _service.Files.Update(metadata, existingId, stream, metadata.MimeType);
            updateRequest.Fields = "id";
            progress = await updateRequest.UploadAsync(cancellationToken);
            uploadedId = updateRequest.ResponseBody?.Id ?? existingId;
        }
        else
        {
            metadata.Parents = [parentId];
            var createRequest = _service.Files.Create(metadata, stream, metadata.MimeType);
            createRequest.Fields = "id";
            progress = await createRequest.UploadAsync(cancellationToken);
            uploadedId = createRequest.ResponseBody?.Id;
        }

        if (progress.Status != UploadStatus.Completed)
        {
            throw new InvalidOperationException(
                $"Drive upload failed for '{relativePath}': {progress.Exception?.Message}", progress.Exception);
        }

        if (uploadedId is not null)
        {
            (_fileIdsByPath ??= new Dictionary<string, string>(StringComparer.Ordinal))[relativePath] = uploadedId;
        }
    }

    public async Task<byte[]?> DownloadAsync(string relativePath, CancellationToken cancellationToken = default)
    {
        RemotePathValidator.Validate(relativePath);
        var fileIds = await EnsureFileIdsAsync(cancellationToken);
        if (!fileIds.TryGetValue(relativePath, out var fileId))
        {
            return null;
        }

        using var stream = new MemoryStream();
        await _service.Files.Get(fileId).DownloadAsync(stream, cancellationToken);
        return stream.ToArray();
    }

    public async Task DeleteAsync(string relativePath, CancellationToken cancellationToken = default)
    {
        RemotePathValidator.Validate(relativePath);
        var fileIds = await EnsureFileIdsAsync(cancellationToken);
        if (!fileIds.TryGetValue(relativePath, out var fileId))
        {
            return;
        }

        await _service.Files.Delete(fileId).ExecuteAsync(cancellationToken);
        fileIds.Remove(relativePath);
    }

    private async Task<Dictionary<string, string>> EnsureFileIdsAsync(CancellationToken cancellationToken)
    {
        if (_fileIdsByPath is not null)
        {
            return _fileIdsByPath;
        }

        var listing = await DriveLister.ListRecursiveWithIdsAsync(_service, _rootFolderId, cancellationToken);
        CacheListing(listing);
        return _fileIdsByPath!;
    }

    private void CacheListing(DriveListing listing)
    {
        _fileIdsByPath = new Dictionary<string, string>(listing.FileIdsByPath, StringComparer.Ordinal);
        foreach (var (path, id) in listing.FolderIdsByPath)
        {
            _folderIdsByPath[path] = id;
        }
    }

    private async Task<string> EnsureFolderChainAsync(string parentPath, CancellationToken cancellationToken)
    {
        var currentId = _rootFolderId;
        if (parentPath.Length == 0)
        {
            return currentId;
        }

        var currentPath = string.Empty;
        foreach (var segment in parentPath.Split('/'))
        {
            currentPath = currentPath.Length == 0 ? segment : currentPath + "/" + segment;
            if (_folderIdsByPath.TryGetValue(currentPath, out var cachedId))
            {
                currentId = cachedId;
                continue;
            }

            var children = await DriveLister.ListFolderAsync(_service, currentId, cancellationToken);
            var existing = children.FirstOrDefault(f => DrivePathMapper.IsFolder(f.MimeType) && f.Name == segment);
            if (existing is not null)
            {
                _folderIdsByPath[currentPath] = existing.Id;
                currentId = existing.Id;
                continue;
            }

            var created = await _service.Files.Create(new DriveFile
            {
                Name = segment,
                MimeType = DrivePathMapper.FolderMimeType,
                Parents = [currentId],
            }).ExecuteAsync(cancellationToken);
            _folderIdsByPath[currentPath] = created.Id;
            currentId = created.Id;
        }

        return currentId;
    }

    private async Task<string?> FindExistingFileAsync(
        string parentId,
        string fileName,
        CancellationToken cancellationToken)
    {
        var children = await DriveLister.ListFolderAsync(_service, parentId, cancellationToken);
        return children.FirstOrDefault(f => !DrivePathMapper.IsFolder(f.MimeType) && f.Name == fileName)?.Id;
    }
}
