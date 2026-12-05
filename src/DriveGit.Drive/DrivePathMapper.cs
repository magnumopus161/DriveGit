using DriveGit.Core;
using DriveFile = Google.Apis.Drive.v3.Data.File;

namespace DriveGit.Drive;

/// <summary>Pure mapping helpers between Drive file resources and remote entries.</summary>
public static class DrivePathMapper
{
    public const string FolderMimeType = "application/vnd.google-apps.folder";
    public const string HashAppProperty = "drivegitHash";

    public static bool IsFolder(string? mimeType) => mimeType == FolderMimeType;

    public static string BuildListQuery(string folderId) =>
        $"'{EscapeQueryValue(folderId)}' in parents and trashed = false";

    public static string EscapeQueryValue(string value) =>
        value.Replace("\\", "\\\\").Replace("'", "\\'");

    public static RemoteEntry ToEntry(string relativePath, DriveFile file) =>
        new(
            relativePath,
            file.Size ?? 0,
            file.AppProperties is not null && file.AppProperties.TryGetValue(HashAppProperty, out var hash)
                ? hash
                : DeriveHash(relativePath));

    /// <summary>
    /// Reconstruct a content hash from a fan-out object path
    /// (<c>objects/ab/cdef...</c>) or a commit id from a commit file name
    /// (<c>commits/&lt;id&gt;.json</c>); <c>null</c> for any other path.
    /// </summary>
    public static string? DeriveHash(string relativePath)
    {
        var segments = relativePath.Split('/');
        if (segments.Length == 3
            && segments[0] == "objects"
            && segments[1].Length == 2
            && segments[2].Length == 62
            && IsHex(segments[1]) && IsHex(segments[2]))
        {
            return (segments[1] + segments[2]).ToLowerInvariant();
        }

        if (segments.Length == 2
            && segments[0] == "commits"
            && segments[1].EndsWith(".json", StringComparison.Ordinal)
            && segments[1].Length == 69
            && IsHex(segments[1][..^5]))
        {
            return segments[1][..^5].ToLowerInvariant();
        }

        return null;
    }

    private static bool IsHex(string value) => value.All(char.IsAsciiHexDigit);
}
