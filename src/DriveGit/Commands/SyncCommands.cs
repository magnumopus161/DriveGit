using DriveGit.Core;
using Spectre.Console;

namespace DriveGit.Commands;

/// <summary>Push local .drivegit contents to the configured remote.</summary>
public static class SyncCommands
{
    /// <param name="path">-p, Repository folder. Defaults to current folder.</param>
    public static async Task<int> Sync(string path = ".", CancellationToken cancellationToken = default)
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
            if (string.IsNullOrWhiteSpace(config.LocalRemotePath))
            {
                AnsiConsole.MarkupLine("[red]No remote configured. Set localRemotePath in .drivegit/config.json.[/]");
                return 1;
            }

            var result = await new SyncService(new LocalFolderRemoteStore(config.LocalRemotePath))
                .PushAsync(root, cancellationToken);
            AnsiConsole.MarkupLine($"[green]Synced to remote: {result.Uploaded.Count} uploaded, {result.Skipped} skipped[/]");
            return 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException)
        {
            AnsiConsole.MarkupLine($"[red]Failed to sync: {Markup.Escape(ex.Message)}[/]");
            return 1;
        }
    }
}
