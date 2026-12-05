using Google.Apis.Drive.v3;
using DriveFile = Google.Apis.Drive.v3.Data.File;

namespace DriveGit.Drive;

/// <summary>Find-or-create helpers for the repository root folder on Drive.</summary>
public static class DriveRemoteFolder
{
    public static async Task<string> EnsureRepositoryFolderAsync(
        DriveService service,
        string folderName,
        CancellationToken cancellationToken = default)
    {
        var request = service.Files.List();
        request.Q = $"name = '{DrivePathMapper.EscapeQueryValue(folderName)}' "
            + $"and mimeType = '{DrivePathMapper.FolderMimeType}' and trashed = false";
        request.Fields = "files(id, name, mimeType)";
        request.PageSize = 100;
        var response = await request.ExecuteAsync(cancellationToken);
        var existing = response.Files?.FirstOrDefault(f => DrivePathMapper.IsFolder(f.MimeType));
        if (existing is not null)
        {
            return existing.Id;
        }

        var created = await service.Files.Create(new DriveFile
        {
            Name = folderName,
            MimeType = DrivePathMapper.FolderMimeType,
        }).ExecuteAsync(cancellationToken);
        return created.Id;
    }
}
