using Google.Apis.Auth.OAuth2;
using Google.Apis.Drive.v3;
using Google.Apis.Services;
using Google.Apis.Util.Store;

namespace DriveGit.Drive;

/// <summary>
/// Creates an authorized <see cref="DriveService"/> through the desktop OAuth
/// flow. Client secrets are loaded from outside the repository and the
/// resulting tokens are cached in a per-user folder.
/// </summary>
public sealed class GoogleAuthService
{
    public GoogleAuthService(string? credentialsPath = null, string? tokenStoreFolder = null)
    {
        var fromEnvironment = Environment.GetEnvironmentVariable("DRIVEGIT_CREDENTIALS");
        CredentialsPath = credentialsPath
            ?? (string.IsNullOrWhiteSpace(fromEnvironment) ? DefaultCredentialsPath : fromEnvironment);
        TokenStoreFolder = tokenStoreFolder ?? DefaultTokenStoreFolder;
    }

    public string CredentialsPath { get; }

    public string TokenStoreFolder { get; }

    public static string DefaultCredentialsPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "DriveGit",
        "credentials.json");

    public static string DefaultTokenStoreFolder => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "DriveGit",
        "token-store");

    public async Task<DriveService> CreateServiceAsync(CancellationToken cancellationToken = default)
    {
        if (!File.Exists(CredentialsPath))
        {
            throw new InvalidOperationException(
                $"Google credentials not found at '{CredentialsPath}'. Create a Google Cloud project, "
                + "enable the Drive API, create Desktop-app OAuth credentials, and download them there "
                + "(or set DRIVEGIT_CREDENTIALS to their path).");
        }

        Directory.CreateDirectory(TokenStoreFolder);
        await using var stream = File.OpenRead(CredentialsPath);
        var clientSecrets = await GoogleClientSecrets.FromStreamAsync(stream);
        var credential = await GoogleWebAuthorizationBroker.AuthorizeAsync(
            clientSecrets.Secrets,
            [DriveService.ScopeConstants.DriveFile],
            "user",
            cancellationToken,
            new FileDataStore(TokenStoreFolder));
        return new DriveService(new BaseClientService.Initializer
        {
            HttpClientInitializer = credential,
            ApplicationName = "DriveGit",
        });
    }
}
