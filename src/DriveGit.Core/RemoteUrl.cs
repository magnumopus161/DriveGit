namespace DriveGit.Core;

/// <summary>Kinds of remote endpoints DriveGit can store as a URL.</summary>
public enum RemoteKind
{
    Local,
    DriveName,
    DriveId,
}

/// <summary>
/// A parsed remote URL: <c>local:&lt;path&gt;</c>,
/// <c>drive:&lt;folder-name&gt;</c>, or <c>drive:id=&lt;folder-id&gt;</c>.
/// The <c>gdrive:</c> scheme is accepted as an alias for <c>drive:</c>.
/// </summary>
public sealed record RemoteUrl(RemoteKind Kind, string Value)
{
    public string CanonicalUrl => Kind switch
    {
        RemoteKind.Local => $"local:{Value}",
        RemoteKind.DriveName => $"drive:{Value}",
        RemoteKind.DriveId => $"drive:id={Value}",
        _ => throw new ArgumentOutOfRangeException(nameof(Kind), Kind, "Unknown remote kind."),
    };

    public static RemoteUrl Parse(string url)
    {
        ArgumentNullException.ThrowIfNull(url);
        var trimmed = url.Trim();
        if (trimmed.StartsWith("local:", StringComparison.OrdinalIgnoreCase))
        {
            var path = trimmed["local:".Length..].Trim();
            if (path.Length == 0)
            {
                throw new ArgumentException("Local remote path is empty.", nameof(url));
            }

            return new RemoteUrl(RemoteKind.Local, Path.GetFullPath(path));
        }

        string? driveRest = null;
        if (trimmed.StartsWith("drive:", StringComparison.OrdinalIgnoreCase))
        {
            driveRest = trimmed["drive:".Length..];
        }
        else if (trimmed.StartsWith("gdrive:", StringComparison.OrdinalIgnoreCase))
        {
            driveRest = trimmed["gdrive:".Length..];
        }

        if (driveRest is not null)
        {
            var rest = driveRest.Trim();
            if (rest.StartsWith("id=", StringComparison.OrdinalIgnoreCase))
            {
                var id = rest["id=".Length..].Trim();
                if (id.Length == 0)
                {
                    throw new ArgumentException("Drive folder id is empty.", nameof(url));
                }

                return new RemoteUrl(RemoteKind.DriveId, id);
            }

            if (rest.Length == 0)
            {
                throw new ArgumentException("Drive folder name is empty.", nameof(url));
            }

            return new RemoteUrl(RemoteKind.DriveName, rest);
        }

        throw new ArgumentException(
            $"Unsupported remote URL '{url}'. Use local:<path> or drive:<folder-name>.",
            nameof(url));
    }

    public static RemoteUrl? FromConfig(RepositoryConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);
        if (!string.IsNullOrWhiteSpace(config.LocalRemotePath))
        {
            return new RemoteUrl(RemoteKind.Local, config.LocalRemotePath);
        }

        if (!string.IsNullOrWhiteSpace(config.RemoteFolderId))
        {
            return new RemoteUrl(RemoteKind.DriveId, config.RemoteFolderId);
        }

        if (!string.IsNullOrWhiteSpace(config.RemoteFolderName))
        {
            return new RemoteUrl(RemoteKind.DriveName, config.RemoteFolderName);
        }

        return null;
    }
}
