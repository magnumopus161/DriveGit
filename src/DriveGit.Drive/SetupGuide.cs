namespace DriveGit.Drive;

/// <summary>One step of the Google setup guide, with its console URL.</summary>
public sealed record SetupStep(int Number, string Title, string Url);

/// <summary>The ordered Google Cloud setup steps shown by <c>drivegit setup</c>.</summary>
public static class SetupGuide
{
    public static IReadOnlyList<SetupStep> Steps { get; } =
    [
        new(1, "Create a Google Cloud project (free, no billing):", "https://console.cloud.google.com/projectcreate"),
        new(2, "Enable the Google Drive API:", "https://console.cloud.google.com/apis/library/drive.googleapis.com"),
        new(3, "Set up Google Auth Platform (app name: DriveGit; user support email: your email; audience: External; contact information: your email; if sign-in is blocked, add yourself under Audience -> Test users):", "https://console.cloud.google.com/apis/credentials/consent"),
        new(4, "Open Clients, click Create client, set Application type: Desktop app, click Create, then download the JSON:", "https://console.cloud.google.com/auth/clients/create"),
    ];
}
