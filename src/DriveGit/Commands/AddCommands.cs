using ConsoleAppFramework;
using DriveGit.Core;
using Spectre.Console;

namespace DriveGit.Commands;

/// <summary>Stage files for the next commit.</summary>
public static class AddCommands
{
    /// <param name="path">-p, Repository folder. Defaults to current folder.</param>
    /// <param name="paths">Files or directories to stage, or '.' for everything.</param>
    public static int Add(string path = ".", [Argument] params string[] paths)
    {
        if (paths.Length == 0)
        {
            AnsiConsole.MarkupLine("[red]Specify what to add, e.g. drivegit add . or drivegit add file.txt[/]");
            return 1;
        }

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
            var staged = new StagingService(store).Stage(root, paths);
            AnsiConsole.MarkupLine($"[green]Added {staged.Count} entries to the index[/]");
            return 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException)
        {
            AnsiConsole.MarkupLine($"[red]Failed to stage files: {Markup.Escape(ex.Message)}[/]");
            return 1;
        }
    }
}
