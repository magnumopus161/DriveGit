using ConsoleAppFramework;
using DriveGit.Core;
using Spectre.Console;

namespace DriveGit.Commands;

/// <summary>Restore the working tree to a snapshot.</summary>
public static class RestoreCommands
{
    /// <param name="commitId">Snapshot id or unique prefix (at least 4 characters).</param>
    /// <param name="path">-p, Repository folder. Defaults to current folder.</param>
    public static int Restore(
        [Argument] string commitId,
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
            var history = new HistoryService();
            var resolvedId = history.ResolveId(root, commitId);
            var store = new ObjectStore(Path.Combine(driveGitDir, "objects"));
            var manifest = new RestoreService(store, history).Restore(root, resolvedId);
            AnsiConsole.MarkupLine(
                $"[green]Restored snapshot {Markup.Escape(manifest.Id[..8])} on {Markup.Escape(manifest.Branch)} ({manifest.Entries.Count} files)[/]");
            return 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException)
        {
            AnsiConsole.MarkupLine($"[red]Failed to restore snapshot: {Markup.Escape(ex.Message)}[/]");
            return 1;
        }
    }
}
