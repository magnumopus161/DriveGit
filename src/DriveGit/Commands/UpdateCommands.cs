using DriveGit.Core;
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
            if (string.IsNullOrWhiteSpace(config.LocalRemotePath))
            {
                AnsiConsole.MarkupLine("[red]No remote configured. Set localRemotePath in .drivegit/config.json.[/]");
                return 1;
            }

            var result = await new SyncService(new LocalFolderRemoteStore(config.LocalRemotePath))
                .PullAsync(root, cancellationToken);
            AnsiConsole.MarkupLine($"[green]Updated from remote: {result.Downloaded.Count} downloaded, {result.Skipped} skipped[/]");
            return 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException)
        {
            AnsiConsole.MarkupLine($"[red]Failed to update: {Markup.Escape(ex.Message)}[/]");
            return 1;
        }
    }
}
