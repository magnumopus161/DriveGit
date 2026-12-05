using DriveGit.Drive;
using File = Google.Apis.Drive.v3.Data.File;

namespace DriveGit.Tests;

public class GoogleDriveMappingTests
{
    [Fact]
    public void BuildListQuery_EscapesFolderId()
    {
        Assert.Equal("'a\\'b\\\\c' in parents and trashed = false", DrivePathMapper.BuildListQuery("a'b\\c"));
    }

    [Fact]
    public void IsFolder_DetectsFolderMimeType()
    {
        Assert.True(DrivePathMapper.IsFolder("application/vnd.google-apps.folder"));
        Assert.False(DrivePathMapper.IsFolder("application/octet-stream"));
        Assert.False(DrivePathMapper.IsFolder(null));
    }

    [Fact]
    public void DeriveHash_ObjectsPathReconstructsHash()
    {
        var hash = "ab" + new string('c', 62);
        Assert.Equal(hash, DrivePathMapper.DeriveHash($"objects/ab/{new string('c', 62)}"));
    }

    [Fact]
    public void DeriveHash_CommitsPathReturnsCommitId()
    {
        Assert.Equal(new string('d', 64), DrivePathMapper.DeriveHash($"commits/{new string('d', 64)}.json"));
    }

    [Theory]
    [InlineData("refs/branches/main")]
    [InlineData("objects/ab/short")]
    [InlineData("objects/zz/" + "cccccccccccccccccccccccccccccccccccccccccccccccccccccccccccccc")]
    [InlineData("index.json")]
    public void DeriveHash_OtherPathsReturnNull(string relativePath)
    {
        Assert.Null(DrivePathMapper.DeriveHash(relativePath));
    }

    [Fact]
    public void ToEntry_AppPropertyHashWinsOverDerived()
    {
        var file = new File
        {
            Name = new string('c', 62),
            MimeType = "application/octet-stream",
            Size = 42,
            AppProperties = new Dictionary<string, string> { ["drivegitHash"] = "custom-hash" },
        };

        var entry = DrivePathMapper.ToEntry($"objects/ab/{new string('c', 62)}", file);

        Assert.Equal(42, entry.Size);
        Assert.Equal("custom-hash", entry.Hash);
    }

    [Fact]
    public void ToEntry_FallsBackToDerivedHashAndZeroSize()
    {
        var file = new File { Name = new string('c', 62), MimeType = "application/octet-stream" };
        var relativePath = $"objects/ab/{new string('c', 62)}";

        var entry = DrivePathMapper.ToEntry(relativePath, file);

        Assert.Equal(relativePath, entry.RelativePath);
        Assert.Equal(0, entry.Size);
        Assert.Equal("ab" + new string('c', 62), entry.Hash);
    }
}
