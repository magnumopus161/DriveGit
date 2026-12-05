using DriveGit.Drive;

namespace DriveGit.Tests;

public class GoogleAuthServiceTests
{
    [Fact]
    public void Constructor_ExplicitPathsExposeGetters()
    {
        var service = new GoogleAuthService(@"C:\custom\creds.json", @"C:\custom\tokens");

        Assert.Equal(@"C:\custom\creds.json", service.CredentialsPath);
        Assert.Equal(@"C:\custom\tokens", service.TokenStoreFolder);
    }

    [Fact]
    public void Constructor_DefaultPathsEndWithDriveGitFolder()
    {
        var service = new GoogleAuthService();

        Assert.EndsWith(Path.Combine("DriveGit", "credentials.json"), service.CredentialsPath);
        Assert.EndsWith(Path.Combine("DriveGit", "token-store"), service.TokenStoreFolder);
    }

    [Fact]
    public async Task CreateServiceAsync_MissingCredentialsThrows()
    {
        var missing = Path.Combine(Path.GetTempPath(), "drivegit-no-such-" + Guid.NewGuid().ToString("N"), "credentials.json");
        var service = new GoogleAuthService(missing, Path.GetTempPath());

        await Assert.ThrowsAsync<InvalidOperationException>(
            async () => await service.CreateServiceAsync());
    }
}
