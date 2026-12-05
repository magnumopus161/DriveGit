using DriveGit.Core;
using DriveGit.Drive;
using Spectre.Console;

namespace DriveGit.Commands;

/// <summary>Pull remote .drivegit contents into this repository.</summary>
public static class UpdateCommands
{
    /// <param name="path">-p, Repository folder. Defaults to current folder.</param>
    public static async Task<int> Update(string path = ".", CancellationToken cancellationToken = default)
    {
        var root = Path.GetFullPath(path);
        var driveGitDir = Path.Combine(root, ".drivegit");
        if (!Directory.Exists(driveGitDir))
        {
            AnsiConsole.MarkupLine($"[red]No DriveGit repository found in {Markup.Escape(root)}[/]");
            return 1;
        }

        try
        {
            var config = RepositoryConfig.Load(driveGitDir);
            IRemoteStore remote;
            if (!string.IsNullOrWhiteSpace(config.LocalRemotePath))
            {
                remote = new LocalFolderRemoteStore(config.LocalRemotePath);
            }
            else
            {
                var service = await new GoogleAuthService().CreateServiceAsync(cancellationToken);
                var folderId = config.RemoteFolderId;
                if (string.IsNullOrWhiteSpace(folderId))
                {
                    var folderName = !string.IsNullOrWhiteSpace(config.RemoteFolderName)
                        ? config.RemoteFolderName
                        : Path.GetFileName(
                            root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
                    folderId = await DriveRemoteFolder.EnsureRepositoryFolderAsync(
                        service,
                        string.IsNullOrWhiteSpace(folderName) ? "DriveGit" : folderName,
                        cancellationToken);
                    config = config with { RemoteFolderId = folderId };
                    config.Save(driveGitDir);
                }

                remote = new GoogleDriveRemoteStore(service, folderId);
            }

            var result = await SyncProgressRunner.RunAsync(
                "pull",
                progress => new SyncService(remote).PullAsync(root, progress, cancellationToken));
            AnsiConsole.MarkupLine($"[green]Updated from remote: {result.Downloaded.Count} downloaded, {result.Skipped} skipped[/]");
            return 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException or Google.GoogleApiException)
        {
            AnsiConsole.MarkupLine($"[red]Failed to update: {Markup.Escape(ex.Message)}[/]");
            return 1;
        }
    }
}
