using System.Text.Json;
using DriveGit.Core;

namespace DriveGit.Tests;

public class TreeMirrorTests
{
    [Fact]
    public async Task MirrorAsync_WritesCommittedTreeWithRealNames()
    {
        var root = CreateRepository();
        var remoteRoot = CreateTempRoot();
        try
        {
            Directory.CreateDirectory(Path.Combine(root, "sub"));
            File.WriteAllText(Path.Combine(root, "hello.txt"), "hello drive");
            File.WriteAllText(Path.Combine(root, "sub", "notes.txt"), "first snapshot");
            CommitAll(root, "first");
            var remote = new LocalFolderRemoteStore(remoteRoot);

            var updated = await new TreeMirrorService().MirrorAsync(root, remote, TestContext.Current.CancellationToken);

            Assert.Equal(2, updated);
            Assert.Equal("hello drive", File.ReadAllText(Path.Combine(remoteRoot, "hello.txt")));
            Assert.Equal("first snapshot", File.ReadAllText(Path.Combine(remoteRoot, "sub", "notes.txt")));
            Assert.True(File.Exists(Path.Combine(remoteRoot, ".drivegit", "mirror.json")));
        }
        finally
        {
            DeleteIfExists(root);
            DeleteIfExists(remoteRoot);
        }
    }

    [Fact]
    public async Task MirrorAsync_SecondRunSkipsUnchangedAndRemovesDeletedFiles()
    {
        var root = CreateRepository();
        var remoteRoot = CreateTempRoot();
        try
        {
            File.WriteAllText(Path.Combine(root, "a.txt"), "one");
            File.WriteAllText(Path.Combine(root, "b.txt"), "two");
            CommitAll(root, "first");
            var remote = new LocalFolderRemoteStore(remoteRoot);
            var mirror = new TreeMirrorService();
            await mirror.MirrorAsync(root, remote, TestContext.Current.CancellationToken);

            File.Delete(Path.Combine(root, "b.txt"));
            File.WriteAllText(Path.Combine(root, "a.txt"), "one v2");
            CommitAll(root, "second");
            var updated = await mirror.MirrorAsync(root, remote, TestContext.Current.CancellationToken);

            Assert.Equal(1, updated);
            Assert.Equal("one v2", File.ReadAllText(Path.Combine(remoteRoot, "a.txt")));
            Assert.False(File.Exists(Path.Combine(remoteRoot, "b.txt")));
            Assert.Equal(1, CountMirrorEntries(remoteRoot));
        }
        finally
        {
            DeleteIfExists(root);
            DeleteIfExists(remoteRoot);
        }
    }

    [Fact]
    public async Task MirrorAsync_WithoutCommitDoesNothing()
    {
        var root = CreateRepository();
        var remoteRoot = CreateTempRoot();
        try
        {
            File.WriteAllText(Path.Combine(root, "a.txt"), "unstaged");

            var updated = await new TreeMirrorService().MirrorAsync(root, new LocalFolderRemoteStore(remoteRoot), TestContext.Current.CancellationToken);

            Assert.Equal(0, updated);
            Assert.False(File.Exists(Path.Combine(remoteRoot, "a.txt")));
        }
        finally
        {
            DeleteIfExists(root);
            DeleteIfExists(remoteRoot);
        }
    }

    [Fact]
    public async Task Sync_DoesNotTransferMirrorManifest()
    {
        var rootA = CreateRepository();
        var rootB = CreateRepository();
        var remoteRoot = CreateTempRoot();
        try
        {
            File.WriteAllText(Path.Combine(rootA, "a.txt"), "hello");
            CommitAll(rootA, "first");
            Directory.CreateDirectory(Path.Combine(rootA, ".drivegit"));
            File.WriteAllText(Path.Combine(rootA, ".drivegit", "mirror.json"), "{\"entries\":{}}");
            var sync = new SyncService(new LocalFolderRemoteStore(remoteRoot));

            var push = await sync.PushAsync(rootA, cancellationToken: TestContext.Current.CancellationToken);

            Assert.DoesNotContain("mirror.json", push.Uploaded);

            Directory.CreateDirectory(Path.Combine(remoteRoot, ".drivegit"));
            File.WriteAllText(Path.Combine(remoteRoot, ".drivegit", "mirror.json"), "{\"remote\":true}");
            var pull = await sync.PullAsync(rootB, cancellationToken: TestContext.Current.CancellationToken);

            Assert.DoesNotContain("mirror.json", pull.Downloaded);
            Assert.False(File.Exists(Path.Combine(rootB, ".drivegit", "mirror.json")));
        }
        finally
        {
            DeleteIfExists(rootA);
            DeleteIfExists(rootB);
            DeleteIfExists(remoteRoot);
        }
    }

    private static int CountMirrorEntries(string remoteRoot)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(remoteRoot, ".drivegit", "mirror.json")));
        return document.RootElement.GetProperty("entries").EnumerateObject().Count();
    }

    private static void CommitAll(string root, string message)
    {
        var store = new ObjectStore(Path.Combine(root, ".drivegit", "objects"));
        new StagingService(store).Stage(root, ["."]);
        new SnapshotService(store).CommitStaged(root, message);
    }

    private static string CreateTempRoot() =>
        Path.Combine(Path.GetTempPath(), "drivegit-mirror-tests-" + Guid.NewGuid().ToString("N"));

    private static void DeleteIfExists(string path)
    {
        if (Directory.Exists(path))
        {
            Directory.Delete(path, recursive: true);
        }
    }

    private static string CreateRepository()
    {
        var root = CreateTempRoot();
        var driveGitDir = Path.Combine(root, ".drivegit");
        Directory.CreateDirectory(Path.Combine(driveGitDir, "objects"));
        Directory.CreateDirectory(Path.Combine(driveGitDir, "commits"));
        Directory.CreateDirectory(Path.Combine(driveGitDir, "refs", "branches"));
        File.WriteAllText(Path.Combine(driveGitDir, "HEAD"), "main\n");
        File.WriteAllText(Path.Combine(driveGitDir, "refs", "branches", "main"), string.Empty);
        File.WriteAllText(Path.Combine(driveGitDir, "index.json"), "{}\n");
        File.WriteAllText(Path.Combine(driveGitDir, "config.json"), "{}\n");
        return root;
    }
}
