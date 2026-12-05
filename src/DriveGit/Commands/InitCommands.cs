using Spectre.Console;

namespace DriveGit.Commands;

/// <summary>Create a DriveGit repository in a folder.</summary>
public static class InitCommands
{
    /// <param name="path">-p, Target folder. Defaults to current folder.</param>
    public static int Init(string path = ".", CancellationToken cancellationToken = default)
    {
        var fullPath = Path.GetFullPath(path);
        var driveGitDir = Path.Combine(fullPath, ".drivegit");

        if (Directory.Exists(driveGitDir))
        {
            AnsiConsole.MarkupLine($"[red]DriveGit repository already exists in {Markup.Escape(fullPath)}[/]");
            return 1;
        }

        try
        {
            Directory.CreateDirectory(Path.Combine(driveGitDir, "objects"));
            Directory.CreateDirectory(Path.Combine(driveGitDir, "commits"));
            Directory.CreateDirectory(Path.Combine(driveGitDir, "refs", "branches"));

            File.WriteAllText(
                Path.Combine(driveGitDir, "config.json"),
                "{\"version\":1,\"defaultBranch\":\"main\"}" + Environment.NewLine);
            File.WriteAllText(
                Path.Combine(driveGitDir, "HEAD"),
                "main" + Environment.NewLine);
            File.WriteAllText(
                Path.Combine(driveGitDir, "index.json"),
                "{}" + Environment.NewLine);
            File.WriteAllText(
                Path.Combine(driveGitDir, "refs", "branches", "main"),
                string.Empty);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AnsiConsole.MarkupLine($"[red]Failed to initialize DriveGit repository: {Markup.Escape(ex.Message)}[/]");
            return 1;
        }

        AnsiConsole.MarkupLine($"[green]Initialized DriveGit repository in {Markup.Escape(fullPath)}[/]");
        return 0;
    }
}
