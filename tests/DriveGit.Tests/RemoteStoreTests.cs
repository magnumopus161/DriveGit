using System.Text;
using CsCheck;
using DriveGit.Core;

namespace DriveGit.Tests;

public class RemoteStoreTests
{
    [Fact]
    public async Task UploadDownload_RoundTripsAndLists()
    {
        var root = CreateTempRoot();
        try
        {
            var store = new LocalFolderRemoteStore(root);
            var content = Encoding.UTF8.GetBytes("hello remote");

            await store.UploadAsync("objects/ab/cdef", content);
            var downloaded = await store.DownloadAsync("objects/ab/cdef");
            var entries = await store.ListAsync();

            Assert.Equal(content, downloaded);
            var entry = Assert.Single(entries);
            Assert.Equal("objects/ab/cdef", entry.RelativePath);
            Assert.Equal(content.Length, entry.Size);
            Assert.Equal(ObjectStore.ComputeHash(content), entry.Hash);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task MissingRootListsEmptyAndDownloadsNull()
    {
        var store = new LocalFolderRemoteStore(CreateTempRoot());

        Assert.Empty(await store.ListAsync());
        Assert.Null(await store.DownloadAsync("objects/ab/cdef"));
    }

    [Fact]
    public async Task Upload_OverwriteReplacesContent()
    {
        var root = CreateTempRoot();
        try
        {
            var store = new LocalFolderRemoteStore(root);
            await store.UploadAsync("refs/branches/main", Encoding.UTF8.GetBytes("one"));
            await store.UploadAsync("refs/branches/main", Encoding.UTF8.GetBytes("two"));

            Assert.Equal("two", Encoding.UTF8.GetString((await store.DownloadAsync("refs/branches/main"))!));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task Delete_RemovesFileAndMissingPathIsNoOp()
    {
        var root = CreateTempRoot();
        try
        {
            var store = new LocalFolderRemoteStore(root);
            await store.UploadAsync("hello.txt", Encoding.UTF8.GetBytes("hello"));

            await store.DeleteAsync("hello.txt");
            await store.DeleteAsync("hello.txt");

            Assert.Null(await store.DownloadAsync("hello.txt"));
            Assert.Empty(await store.ListAsync());
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Theory]
    [InlineData("../evil")]
    [InlineData("/absolute/path")]
    [InlineData("a//b")]
    [InlineData("a/./b")]
    [InlineData("a/../b")]
    [InlineData("")]
    public async Task Upload_InvalidPathsThrow(string relativePath)
    {
        var store = new LocalFolderRemoteStore(CreateTempRoot());

        await Assert.ThrowsAsync<ArgumentException>(
            async () => await store.UploadAsync(relativePath, [1, 2, 3]));
    }

    [Fact]
    public void UploadDownload_PropertyRoundTripsArbitraryContent()
    {
        var root = CreateTempRoot();
        try
        {
            var store = new LocalFolderRemoteStore(root);

            // Sequential: every generated case reuses the same remote path.
            Gen.Byte.Array.Sample(content =>
            {
                store.UploadAsync("objects/ab/cdef", content).GetAwaiter().GetResult();
                var downloaded = store.DownloadAsync("objects/ab/cdef").GetAwaiter().GetResult();
                return downloaded is not null && downloaded.SequenceEqual(content);
            }, threads: 1);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static string CreateTempRoot() =>
        Path.Combine(Path.GetTempPath(), "drivegit-remote-tests-" + Guid.NewGuid().ToString("N"));
}
