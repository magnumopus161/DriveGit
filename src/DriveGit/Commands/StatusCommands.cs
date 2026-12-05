using DriveGit.Core;
using Spectre.Console;

namespace DriveGit.Commands;

/// <summary>Show staged and unstaged changes relative to HEAD.</summary>
public static class StatusCommands
{
    /// <param name="path">-p, Repository folder. Defaults to current folder.</param>
    public static int Status(string path = ".", CancellationToken cancellationToken = default)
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
            var status = new StatusService().GetStatus(root);
            var headText = status.Head is null ? string.Empty : $" (HEAD {Markup.Escape(status.Head[..8])})";
            AnsiConsole.MarkupLine($"On branch [bold]{Markup.Escape(status.Branch)}[/]{headText}");

            if (status.IsClean)
            {
                AnsiConsole.MarkupLine("[green]Nothing to commit, working tree clean[/]");
                return 0;
            }

            PrintRows(
                "Changes to be committed:",
                ("green", "added", status.StagedAdded),
                ("yellow", "modified", status.StagedModified),
                ("red", "deleted", status.StagedDeleted));
            PrintRows(
                "Changes not staged for commit:",
                ("yellow", "modified", status.UnstagedModified),
                ("red", "deleted", status.UnstagedDeleted));
            PrintRows(
                "Untracked files:",
                ("grey", "untracked", status.UnstagedAdded));
            return 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException)
        {
            AnsiConsole.MarkupLine($"[red]Failed to read status: {Markup.Escape(ex.Message)}[/]");
            return 1;
        }
    }

    private static void PrintRows(
        string title,
        params (string Color, string Label, IReadOnlyList<string> Paths)[] groups)
    {
        if (groups.All(g => g.Paths.Count == 0))
        {
            return;
        }

        AnsiConsole.MarkupLine($"[bold]{Markup.Escape(title)}[/]");
        foreach (var (color, label, paths) in groups)
        {
            foreach (var path in paths)
            {
                AnsiConsole.MarkupLine($"  [{color}]{label}:[/] {Markup.Escape(path)}");
            }
        }
    }
}
