using ConsoleAppFramework;
using DriveGit.Commands;
using Spectre.Console;

var app = ConsoleApp.Create();
app.Add("", () => AnsiConsole.MarkupLine("[bold green]DriveGit[/] scaffold. Run with --help to see commands."));
app.Add("init", InitCommands.Init);
await app.RunAsync(args);
