using DriveGit.Core;
using Spectre.Console;

namespace DriveGit.Commands;

/// <summary>Renders sync progress synchronously as one line per transferred file.</summary>
internal sealed class ConsoleProgress : IProgress<SyncProgress>
{
    public void Report(SyncProgress value)
    {
        var direction = value.Direction == SyncDirection.Push ? "push" : "pull";
        AnsiConsole.MarkupLine(
            $"[grey]{direction} {Markup.Escape(value.RelativePath)} ({value.Current}/{value.Total})[/]");
    }
}
