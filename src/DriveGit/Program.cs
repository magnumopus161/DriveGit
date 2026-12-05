using ConsoleAppFramework;
using DriveGit.Commands;
using Spectre.Console;

var app = ConsoleApp.Create();
app.Add("", () => AnsiConsole.MarkupLine("[bold green]DriveGit[/] scaffold. Run with --help to see commands."));
app.Add("init", InitCommands.Init);
app.Add("save", SaveCommands.Save);
app.Add("history", HistoryCommands.History);
app.Add("restore", RestoreCommands.Restore);
app.Add("diff", DiffCommands.Diff);
await app.RunAsync(args);
