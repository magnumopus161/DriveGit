using DriveGit.Core;

namespace DriveGit.Tests;

public class RepositoryConfigTests
{
    [Fact]
    public void Load_MissingFileReturnsDefaults()
    {
        var driveGitDir = Path.Combine(Path.GetTempPath(), "drivegit-config-tests-" + Guid.NewGuid().ToString("N"));

        var config = RepositoryConfig.Load(driveGitDir);

        Assert.Equal(1, config.Version);
        Assert.Equal("main", config.DefaultBranch);
        Assert.Null(config.RemoteFolderId);
        Assert.Null(config.LocalRemotePath);
    }

    [Fact]
    public void SaveLoad_RoundTripsRemoteFields()
    {
        var driveGitDir = Path.Combine(Path.GetTempPath(), "drivegit-config-tests-" + Guid.NewGuid().ToString("N"));
        try
        {
            var expected = new RepositoryConfig(
                Version: 1,
                DefaultBranch: "main",
                RemoteFolderId: "folder-123",
                RemoteFolderName: "Repo.drivegit",
                LocalRemotePath: @"C:\remote\folder");

            expected.Save(driveGitDir);
            var loaded = RepositoryConfig.Load(driveGitDir);

            Assert.Equal(expected, loaded);
        }
        finally
        {
            if (Directory.Exists(driveGitDir))
            {
                Directory.Delete(driveGitDir, recursive: true);
            }
        }
    }

    [Fact]
    public void Save_FreshConfigOmitsNullRemoteFields()
    {
        var driveGitDir = Path.Combine(Path.GetTempPath(), "drivegit-config-tests-" + Guid.NewGuid().ToString("N"));
        try
        {
            new RepositoryConfig().Save(driveGitDir);

            var json = File.ReadAllText(Path.Combine(driveGitDir, "config.json"));
            Assert.Contains("\"version\":1", json);
            Assert.Contains("\"defaultBranch\":\"main\"", json);
            Assert.DoesNotContain("remoteFolderId", json);
            Assert.DoesNotContain("remoteFolderName", json);
            Assert.DoesNotContain("localRemotePath", json);
        }
        finally
        {
            if (Directory.Exists(driveGitDir))
            {
                Directory.Delete(driveGitDir, recursive: true);
            }
        }
    }
}
