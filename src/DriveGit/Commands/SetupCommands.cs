using System.Diagnostics;
using DriveGit.Drive;
using Spectre.Console;

namespace DriveGit.Commands;

/// <summary>Print step-by-step Google Drive setup instructions with links.</summary>
public static class SetupCommands
{
    /// <param name="credentialsFile">-f, Downloaded Google OAuth JSON file to copy into place.</param>
    /// <param name="open">Open each Google page in your browser and wait for Enter between steps.</param>
    /// <summary>Guide the user through Google credentials setup.</summary>
    public static int Setup(string credentialsFile = "", bool open = false, CancellationToken cancellationToken = default)
    {
        var auth = new GoogleAuthService();
        var credentialsDir = Path.GetDirectoryName(auth.CredentialsPath)!;
        Directory.CreateDirectory(credentialsDir);

        if (!string.IsNullOrWhiteSpace(credentialsFile))
        {
            try
            {
                auth.InstallCredentialsFile(credentialsFile);
                AnsiConsole.MarkupLine($"[green]Credentials installed at {Markup.Escape(auth.CredentialsPath)}[/]");
                AnsiConsole.MarkupLine("Run [bold]drivegit push[/] inside a project folder to sign in.");
                return 0;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
            {
                AnsiConsole.MarkupLine($"[red]Failed to install credentials: {Markup.Escape(ex.Message)}[/]");
                return 1;
            }
        }

        if (File.Exists(auth.CredentialsPath))
        {
            AnsiConsole.MarkupLine($"[green]Google credentials found at {Markup.Escape(auth.CredentialsPath)}[/]");
            AnsiConsole.MarkupLine("Run [bold]drivegit push[/] inside a project folder to sign in.");
            return 0;
        }

        var downloadedFrom = auth.TryInstallLatestDownloadedCredentials();
        if (downloadedFrom is not null)
        {
            AnsiConsole.MarkupLine($"[green]Detected downloaded credentials at {Markup.Escape(downloadedFrom)} and installed them at {Markup.Escape(auth.CredentialsPath)}[/]");
            AnsiConsole.MarkupLine("Run [bold]drivegit push[/] inside a project folder to sign in.");
            return 0;
        }

        AnsiConsole.MarkupLine($"[yellow]Google credentials not found at {Markup.Escape(auth.CredentialsPath)}[/]");
        AnsiConsole.MarkupLine($"The folder [bold]{Markup.Escape(credentialsDir)}[/] has been created for you.");
        AnsiConsole.MarkupLine("Follow these steps:");
        if (open)
        {
            RunOpenWizard();
        }
        else
        {
            foreach (var step in SetupGuide.Steps)
            {
                PrintStep(step.Number, step.Title, step.Url);
            }
        }
        AnsiConsole.MarkupLine("  5. Download the JSON (setup checks your Downloads folder automatically on the next run), or run this command with its path:");
        AnsiConsole.MarkupLine("     [bold]drivegit setup --credentials-file \"<downloaded-json-path>\"[/]");
        AnsiConsole.MarkupLine($"     Or move it yourself to [bold]{Markup.Escape(credentialsDir)}\\credentials.json[/]");
        AnsiConsole.MarkupLine("  6. Run [bold]drivegit push[/] inside a project folder and sign in in your browser.");
        return 1;
    }

    private static void RunOpenWizard()
    {
        foreach (var step in SetupGuide.Steps)
        {
            AnsiConsole.MarkupLine($"{step.Number}/4. {Markup.Escape(step.Title)}");
            AnsiConsole.MarkupLine($"[link={step.Url}]{step.Url}[/]");
            if (!TryOpenUrl(step.Url))
            {
                AnsiConsole.MarkupLine("[yellow]Could not open your browser; copy the link above.[/]");
            }

            AnsiConsole.MarkupLine("[bold]Press Enter when done with this step...[/]");
            if (Console.ReadLine() is null)
            {
                AnsiConsole.MarkupLine("[yellow]Input closed; remaining steps are skipped.[/]");
                break;
            }
        }
    }

    private static bool TryOpenUrl(string url)
    {
        if (Environment.GetEnvironmentVariable("DRIVEGIT_NO_BROWSER") == "1")
        {
            AnsiConsole.MarkupLine($"[grey](dry run) Would open: {Markup.Escape(url)}[/]");
            return true;
        }

        try
        {
            ProcessStartInfo startInfo;
            if (OperatingSystem.IsWindows())
            {
                startInfo = new ProcessStartInfo(url) { UseShellExecute = true };
            }
            else if (OperatingSystem.IsMacOS())
            {
                startInfo = new ProcessStartInfo("open");
                startInfo.ArgumentList.Add(url);
            }
            else
            {
                startInfo = new ProcessStartInfo("xdg-open");
                startInfo.ArgumentList.Add(url);
            }

            using var process = Process.Start(startInfo);
            return process is not null;
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return false;
        }
    }

    private static void PrintStep(int number, string text, string url) =>
        AnsiConsole.MarkupLine($"  {number}. {Markup.Escape(text)} [link={url}]{url}[/]");
}
