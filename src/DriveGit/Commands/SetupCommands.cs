using DriveGit.Drive;
using Spectre.Console;

namespace DriveGit.Commands;

/// <summary>Print step-by-step Google Drive setup instructions with links.</summary>
public static class SetupCommands
{
    /// <summary>Guide the user through Google credentials setup.</summary>
    public static int Setup(CancellationToken cancellationToken = default)
    {
        var auth = new GoogleAuthService();
        var credentialsDir = Path.GetDirectoryName(auth.CredentialsPath)!;
        Directory.CreateDirectory(credentialsDir);

        if (File.Exists(auth.CredentialsPath))
        {
            AnsiConsole.MarkupLine($"[green]Google credentials found at {Markup.Escape(auth.CredentialsPath)}[/]");
            AnsiConsole.MarkupLine("Run [bold]drivegit sync[/] inside a project folder to sign in.");
            return 0;
        }

        AnsiConsole.MarkupLine($"[yellow]Google credentials not found at {Markup.Escape(auth.CredentialsPath)}[/]");
        AnsiConsole.MarkupLine($"The folder [bold]{Markup.Escape(credentialsDir)}[/] has been created for you.");
        AnsiConsole.MarkupLine("Follow these steps:");
        PrintStep(1, "Create a Google Cloud project (free, no billing):", "https://console.cloud.google.com/projectcreate");
        PrintStep(2, "Enable the Drive API, then click Enable:", "https://console.cloud.google.com/apis/library/drive.googleapis.com");
        PrintStep(3, "Set up Google Auth Platform (app name: DriveGit, your email; audience: External, add yourself as a test user):", "https://console.cloud.google.com/apis/credentials/consent");
        PrintStep(4, "Create credentials -> OAuth client ID -> Application type: Desktop app -> Create, then download the JSON:", "https://console.cloud.google.com/apis/credentials");
        AnsiConsole.MarkupLine($"  5. Rename the downloaded JSON to [bold]credentials.json[/] and place it in:");
        AnsiConsole.MarkupLine($"     [bold]{Markup.Escape(credentialsDir)}[/]");
        AnsiConsole.MarkupLine("  6. Run [bold]drivegit sync[/] inside a project folder and sign in in your browser.");
        return 1;
    }

    private static void PrintStep(int number, string text, string url) =>
        AnsiConsole.MarkupLine($"  {number}. {Markup.Escape(text)} [link={url}]{url}[/]");
}
