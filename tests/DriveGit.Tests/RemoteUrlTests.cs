using DriveGit.Core;

namespace DriveGit.Tests;

public class RemoteUrlTests
{
    [Fact]
    public void Parse_LocalPathBecomesAbsolute()
    {
        var url = RemoteUrl.Parse(@"local:C:\remotes\myrepo");

        Assert.Equal(RemoteKind.Local, url.Kind);
        Assert.Equal(@"C:\remotes\myrepo", url.Value);
        Assert.Equal(@"local:C:\remotes\myrepo", url.CanonicalUrl);
    }

    [Fact]
    public void Parse_DriveName()
    {
        var url = RemoteUrl.Parse("drive:MyRepo.drivegit");

        Assert.Equal(RemoteKind.DriveName, url.Kind);
        Assert.Equal("MyRepo.drivegit", url.Value);
        Assert.Equal("drive:MyRepo.drivegit", url.CanonicalUrl);
    }

    [Fact]
    public void Parse_DriveId()
    {
        var url = RemoteUrl.Parse("drive:id=folder-123");

        Assert.Equal(RemoteKind.DriveId, url.Kind);
        Assert.Equal("folder-123", url.Value);
        Assert.Equal("drive:id=folder-123", url.CanonicalUrl);
    }

    [Fact]
    public void Parse_GdriveAliasMapsToDriveName()
    {
        var url = RemoteUrl.Parse("gdrive:MyRepo.drivegit");

        Assert.Equal(RemoteKind.DriveName, url.Kind);
        Assert.Equal("drive:MyRepo.drivegit", url.CanonicalUrl);
    }

    [Theory]
    [InlineData("https://example.com/repo.git")]
    [InlineData("local:")]
    [InlineData("drive:")]
    [InlineData("")]
    public void Parse_UnsupportedThrows(string url)
    {
        Assert.Throws<ArgumentException>(() => RemoteUrl.Parse(url));
    }

    [Fact]
    public void FromConfig_PrefersLocalThenIdThenName()
    {
        var local = new RepositoryConfig(
            RemoteFolderId: "id-1",
            RemoteFolderName: "name-1",
            LocalRemotePath: @"C:\remotes\a");
        var byId = new RepositoryConfig(RemoteFolderId: "id-1", RemoteFolderName: "name-1");
        var byName = new RepositoryConfig(RemoteFolderName: "name-1");

        Assert.Equal(RemoteKind.Local, RemoteUrl.FromConfig(local)!.Kind);
        Assert.Equal(RemoteKind.DriveId, RemoteUrl.FromConfig(byId)!.Kind);
        Assert.Equal(RemoteKind.DriveName, RemoteUrl.FromConfig(byName)!.Kind);
        Assert.Null(RemoteUrl.FromConfig(new RepositoryConfig()));
    }

    [Fact]
    public void WithRemote_ClearsOtherFields()
    {
        var config = new RepositoryConfig(
            RemoteFolderId: "id-1",
            RemoteFolderName: "name-1",
            LocalRemotePath: @"C:\remotes\a");

        var local = config.WithRemote(new RemoteUrl(RemoteKind.Local, @"C:\remotes\b"));
        Assert.Equal(@"C:\remotes\b", local.LocalRemotePath);
        Assert.Null(local.RemoteFolderId);
        Assert.Null(local.RemoteFolderName);

        var drive = config.WithRemote(new RemoteUrl(RemoteKind.DriveName, "Other.drivegit"));
        Assert.Null(drive.LocalRemotePath);
        Assert.Null(drive.RemoteFolderId);
        Assert.Equal("Other.drivegit", drive.RemoteFolderName);
    }
}
