using DriveGit.Core;
using Spectre.Console;

namespace DriveGit.Commands;

/// <summary>Create a commit from the staged entries.</summary>
public static class CommitCommands
{
    /// <param name="message">-m, Commit message. Defaults to a generated timestamp message.</param>
    /// <param name="path">-p, Repository folder. Defaults to current folder.</param>
    public static int Commit(
        string message = "",
        string path = ".",
        CancellationToken cancellationToken = default)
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
            var store = new ObjectStore(Path.Combine(driveGitDir, "objects"));
            var manifest = new SnapshotService(store).CommitStaged(root, message);
            AnsiConsole.MarkupLine(
                $"[green]Committed {Markup.Escape(manifest.Id[..8])} on {Markup.Escape(manifest.Branch)} ({manifest.Entries.Count} files)[/]");
            return 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException)
        {
            AnsiConsole.MarkupLine($"[red]Failed to commit: {Markup.Escape(ex.Message)}[/]");
            return 1;
        }
    }
}
