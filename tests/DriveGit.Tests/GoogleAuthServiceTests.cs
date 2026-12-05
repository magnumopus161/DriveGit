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

    [Fact]
    public void InstallCredentialsFile_CopiesValidGoogleJson()
    {
        var root = Path.Combine(Path.GetTempPath(), "drivegit-install-tests-" + Guid.NewGuid().ToString("N"));
        try
        {
            var source = Path.Combine(root, "downloaded.json");
            var destination = Path.Combine(root, "dest", "credentials.json");
            Directory.CreateDirectory(root);
            File.WriteAllText(source, "{\"installed\":{\"client_id\":\"x\",\"client_secret\":\"y\"}}");

            new GoogleAuthService(destination, Path.Combine(root, "tokens")).InstallCredentialsFile(source);

            Assert.Equal(File.ReadAllText(source), File.ReadAllText(destination));
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }

    [Fact]
    public void InstallCredentialsFile_MissingSourceThrowsFileNotFound()
    {
        var root = Path.Combine(Path.GetTempPath(), "drivegit-install-tests-" + Guid.NewGuid().ToString("N"));
        var service = new GoogleAuthService(
            Path.Combine(root, "credentials.json"),
            Path.Combine(root, "tokens"));

        Assert.Throws<FileNotFoundException>(
            () => service.InstallCredentialsFile(Path.Combine(root, "nope.json")));
    }

    [Fact]
    public void InstallCredentialsFile_InvalidJsonThrowsInvalidOperation()
    {
        var root = Path.Combine(Path.GetTempPath(), "drivegit-install-tests-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(root);
            var source = Path.Combine(root, "downloaded.json");
            File.WriteAllText(source, "not json");
            var service = new GoogleAuthService(Path.Combine(root, "credentials.json"), Path.Combine(root, "tokens"));

            Assert.Throws<InvalidOperationException>(() => service.InstallCredentialsFile(source));
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }

    [Fact]
    public void InstallCredentialsFile_WrongShapeThrowsInvalidOperation()
    {
        var root = Path.Combine(Path.GetTempPath(), "drivegit-install-tests-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(root);
            var source = Path.Combine(root, "downloaded.json");
            File.WriteAllText(source, "{\"foo\":1}");
            var service = new GoogleAuthService(Path.Combine(root, "credentials.json"), Path.Combine(root, "tokens"));

            Assert.Throws<InvalidOperationException>(() => service.InstallCredentialsFile(source));
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }

    [Fact]
    public void InstallCredentialsFile_SamePathIsNoOp()
    {
        var root = Path.Combine(Path.GetTempPath(), "drivegit-install-tests-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(root);
            var destination = Path.Combine(root, "credentials.json");
            File.WriteAllText(destination, "{\"installed\":{}}");

            new GoogleAuthService(destination, Path.Combine(root, "tokens")).InstallCredentialsFile(destination);

            Assert.Equal("{\"installed\":{}}", File.ReadAllText(destination));
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }
}
