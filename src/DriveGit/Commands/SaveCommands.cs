using DriveGit.Core;
using Spectre.Console;

namespace DriveGit.Commands;

/// <summary>Create a snapshot of the working tree.</summary>
public static class SaveCommands
{
    /// <param name="path">-p, Repository folder. Defaults to current folder.</param>
    /// <param name="message">-m, Snapshot message. Defaults to a generated timestamp message.</param>
    public static int Save(
        string path = ".",
        string message = "",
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
            var manifest = new SnapshotService(store).Save(root, message);
            AnsiConsole.MarkupLine(
                $"[green]Saved snapshot {Markup.Escape(manifest.Id[..8])} on {Markup.Escape(manifest.Branch)} ({manifest.Entries.Count} files)[/]");
            return 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            AnsiConsole.MarkupLine($"[red]Failed to save snapshot: {Markup.Escape(ex.Message)}[/]");
            return 1;
        }
    }
}
