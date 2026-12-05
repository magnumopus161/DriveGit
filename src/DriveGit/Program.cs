using ConsoleAppFramework;

var app = ConsoleApp.Create();
app.Add("", () => Console.WriteLine("DriveGit. Run with --help to see commands."));
await app.RunAsync(args);
