using ConsoleAppFramework;
using DriveGit.Core;
using Spectre.Console;

namespace DriveGit.Commands;

/// <summary>Show path-level differences between two snapshots.</summary>
public static class DiffCommands
{
    /// <param name="fromId">Base snapshot id or unique prefix (at least 4 characters).</param>
    /// <param name="toId">Target snapshot id or unique prefix (at least 4 characters).</param>
    /// <param name="path">-p, Repository folder. Defaults to current folder.</param>
    public static int Diff(
        [Argument] string fromId,
        [Argument] string toId,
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
            var resolvedFrom = history.ResolveId(root, fromId);
            var resolvedTo = history.ResolveId(root, toId);
            var diff = new DiffService(history).Compare(root, resolvedFrom, resolvedTo);

            if (diff.Added.Count == 0 && diff.Removed.Count == 0 && diff.Changed.Count == 0)
            {
                AnsiConsole.MarkupLine(
                    $"[green]No differences between {Markup.Escape(resolvedFrom[..8])} and {Markup.Escape(resolvedTo[..8])}.[/]");
                return 0;
            }

            var table = new Table()
                .AddColumn("Change")
                .AddColumn("Path");
            foreach (var p in diff.Added)
            {
                table.AddRow("[green]Added[/]", Markup.Escape(p));
            }

            foreach (var p in diff.Removed)
            {
                table.AddRow("[red]Removed[/]", Markup.Escape(p));
            }

            foreach (var p in diff.Changed)
            {
                table.AddRow("[yellow]Changed[/]", Markup.Escape(p));
            }

            AnsiConsole.Write(table);
            AnsiConsole.MarkupLine(
                $"{diff.Added.Count} added, {diff.Removed.Count} removed, {diff.Changed.Count} changed, {diff.UnchangedCount} unchanged");
            return 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException)
        {
            AnsiConsole.MarkupLine($"[red]Failed to diff snapshots: {Markup.Escape(ex.Message)}[/]");
            return 1;
        }
    }
}
