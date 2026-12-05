using System.Globalization;
using DriveGit.Core;
using Spectre.Console;

namespace DriveGit.Commands;

/// <summary>Show snapshot history, newest first.</summary>
public static class HistoryCommands
{
    /// <param name="path">-p, Repository folder. Defaults to current folder.</param>
    public static int History(string path = ".", CancellationToken cancellationToken = default)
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
            var items = new HistoryService().List(root);
            if (items.Count == 0)
            {
                AnsiConsole.MarkupLine("[yellow]No snapshots yet. Run 'drivegit add' and 'drivegit commit' first.[/]");
                return 0;
            }

            var table = new Table()
                .AddColumn("Commit")
                .AddColumn("Date")
                .AddColumn("Message")
                .AddColumn("Parent");
            foreach (var item in items)
            {
                table.AddRow(
                    Markup.Escape(item.Id[..8]),
                    item.Timestamp.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture),
                    Markup.Escape(item.Message),
                    item.Parent is null ? "-" : Markup.Escape(item.Parent[..8]));
            }

            AnsiConsole.Write(table);
            return 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            AnsiConsole.MarkupLine($"[red]Failed to read history: {Markup.Escape(ex.Message)}[/]");
            return 1;
        }
    }
}
