using DriveGit.Core;
using Google.Apis.Drive.v3;
using DriveFile = Google.Apis.Drive.v3.Data.File;

namespace DriveGit.Drive;

/// <summary>Full recursive listing result: entries plus the path → Drive id maps.</summary>
public sealed record DriveListing(
    IReadOnlyList<RemoteEntry> Entries,
    IReadOnlyDictionary<string, string> FileIdsByPath,
    IReadOnlyDictionary<string, string> FolderIdsByPath);

/// <summary>Breadth-first recursive listing of a Drive folder tree.</summary>
public static class DriveLister
{
    public static async Task<IReadOnlyList<DriveFile>> ListFolderAsync(
        DriveService service,
        string folderId,
        CancellationToken cancellationToken = default)
    {
        var results = new List<DriveFile>();
        string? pageToken = null;
        do
        {
            var request = service.Files.List();
            request.Q = DrivePathMapper.BuildListQuery(folderId);
            request.Fields = "nextPageToken, files(id, name, mimeType, size, appProperties)";
            request.PageSize = 1000;
            request.PageToken = pageToken;
            var response = await request.ExecuteAsync(cancellationToken);
            if (response.Files is not null)
            {
                results.AddRange(response.Files);
            }

            pageToken = response.NextPageToken;
        }
        while (!string.IsNullOrEmpty(pageToken));

        return results;
    }

    public static async Task<IReadOnlyList<RemoteEntry>> ListRecursiveAsync(
        DriveService service,
        string rootFolderId,
        CancellationToken cancellationToken = default) =>
        (await ListRecursiveWithIdsAsync(service, rootFolderId, cancellationToken)).Entries;

    public static async Task<DriveListing> ListRecursiveWithIdsAsync(
        DriveService service,
        string rootFolderId,
        CancellationToken cancellationToken = default)
    {
        var entries = new List<RemoteEntry>();
        var fileIds = new Dictionary<string, string>(StringComparer.Ordinal);
        var folderIds = new Dictionary<string, string>(StringComparer.Ordinal) { [""] = rootFolderId };
        var visitedFolderIds = new HashSet<string>(StringComparer.Ordinal) { rootFolderId };
        var queue = new Queue<(string FolderId, string Prefix)>();
        queue.Enqueue((rootFolderId, string.Empty));

        while (queue.Count > 0)
        {
            var (folderId, prefix) = queue.Dequeue();
            foreach (var file in await ListFolderAsync(service, folderId, cancellationToken))
            {
                var relativePath = prefix.Length == 0 ? file.Name : prefix + "/" + file.Name;
                if (DrivePathMapper.IsFolder(file.MimeType))
                {
                    folderIds[relativePath] = file.Id;
                    if (visitedFolderIds.Add(file.Id))
                    {
                        queue.Enqueue((file.Id, relativePath));
                    }
                }
                else
                {
                    entries.Add(DrivePathMapper.ToEntry(relativePath, file));
                    fileIds[relativePath] = file.Id;
                }
            }
        }

        entries.Sort((a, b) => StringComparer.Ordinal.Compare(a.RelativePath, b.RelativePath));
        return new DriveListing(entries, fileIds, folderIds);
    }
}
