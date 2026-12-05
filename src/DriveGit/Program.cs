using ConsoleAppFramework;
using DriveGit.Commands;
using Spectre.Console;

var app = ConsoleApp.Create();
app.Add("", () => AnsiConsole.MarkupLine("[bold green]DriveGit[/] scaffold. Run with --help to see commands."));
app.Add("init", InitCommands.Init);
app.Add("status", StatusCommands.Status);
app.Add("add", AddCommands.Add);
app.Add("commit", CommitCommands.Commit);
app.Add("log", HistoryCommands.History);
app.Add("diff", DiffCommands.Diff);
app.Add("checkout", RestoreCommands.Restore);
app.Add("push", SyncCommands.Sync);
app.Add("pull", UpdateCommands.Update);
app.Add("remote", RemoteCommands.Remote);
app.Add("setup", SetupCommands.Setup);
await app.RunAsync(args);
