using System.Text.Json;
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

    /// <summary>Validate a downloaded Google OAuth JSON file and copy it to <see cref="CredentialsPath"/>.</summary>
    public void InstallCredentialsFile(string sourcePath)
    {
        ArgumentNullException.ThrowIfNull(sourcePath);
        var sourceFullPath = Path.GetFullPath(sourcePath);
        if (!File.Exists(sourceFullPath))
        {
            throw new FileNotFoundException($"Credentials file not found: '{sourcePath}'.", sourceFullPath);
        }

        var destinationFullPath = Path.GetFullPath(CredentialsPath);
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        if (string.Equals(sourceFullPath, destinationFullPath, comparison))
        {
            return;
        }

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(File.ReadAllText(sourceFullPath));
        }
        catch (JsonException ex)
        {
            throw new InvalidOperationException("Credentials file is not valid JSON.", ex);
        }

        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !(root.TryGetProperty("installed", out _) || root.TryGetProperty("web", out _)))
            {
                throw new InvalidOperationException(
                    "Credentials file is not a Google OAuth client secrets JSON (missing 'installed' object).");
            }
        }

        Directory.CreateDirectory(Path.GetDirectoryName(destinationFullPath)!);
        File.Copy(sourceFullPath, destinationFullPath, overwrite: true);
    }

    /// <summary>Install the newest valid <c>client_secret*.json</c> found in the downloads folder; returns its path or <c>null</c>.</summary>
    public string? TryInstallLatestDownloadedCredentials(string? downloadsFolder = null)
    {
        var folder = downloadsFolder
            ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
        if (!Directory.Exists(folder))
        {
            return null;
        }

        var candidates = Directory.EnumerateFiles(folder, "client_secret*.json")
            .OrderByDescending(p => File.GetLastWriteTimeUtc(p));
        foreach (var candidate in candidates)
        {
            try
            {
                InstallCredentialsFile(candidate);
                return Path.GetFullPath(candidate);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
            {
                continue;
            }
        }

        return null;
    }

    public async Task<DriveService> CreateServiceAsync(CancellationToken cancellationToken = default)
    {
        if (!File.Exists(CredentialsPath))
        {
            throw new InvalidOperationException(
                $"Google credentials not found at '{CredentialsPath}'. Run 'drivegit setup' for step-by-step instructions.");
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
