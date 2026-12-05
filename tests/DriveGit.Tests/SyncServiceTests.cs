using CsCheck;
using DriveGit.Core;

namespace DriveGit.Tests;

public class SyncServiceTests
{
    [Fact]
    public async Task Push_UploadsMetadataAndSecondPushSkipsEverything()
    {
        var root = CreateRepository();
        var remoteRoot = CreateTempRoot();
        try
        {
            File.WriteAllText(Path.Combine(root, "a.txt"), "hello");
            var saved = new SnapshotService(CreateStore(root)).Save(root, "first");
            var remote = new LocalFolderRemoteStore(remoteRoot);
            var sync = new SyncService(remote);

            var first = await sync.PushAsync(root, cancellationToken: TestContext.Current.CancellationToken);

            Assert.Contains($"commits/{saved.Id}.json", first.Uploaded);
            Assert.Contains("index.json", first.Uploaded);
            Assert.Contains("refs/branches/main", first.Uploaded);
            Assert.Contains(first.Uploaded, p => p.StartsWith("objects/", StringComparison.Ordinal));
            Assert.DoesNotContain("config.json", first.Uploaded);
            Assert.Equal(0, first.Skipped);
            Assert.Equal(first.Uploaded.Count, (await remote.ListAsync(TestContext.Current.CancellationToken)).Count);

            var second = await sync.PushAsync(root, cancellationToken: TestContext.Current.CancellationToken);
            Assert.Empty(second.Uploaded);
            Assert.Equal(first.Uploaded.Count, second.Skipped);
        }
        finally
        {
            DeleteIfExists(root);
            DeleteIfExists(remoteRoot);
        }
    }

    [Fact]
    public async Task Pull_IntoFreshRepoRestoresHistory()
    {
        var rootA = CreateRepository();
        var rootB = CreateRepository();
        var remoteRoot = CreateTempRoot();
        try
        {
            var snapshotsA = new SnapshotService(CreateStore(rootA));
            File.WriteAllText(Path.Combine(rootA, "a.txt"), "one");
            var first = snapshotsA.Save(rootA, "first");
            File.WriteAllText(Path.Combine(rootA, "a.txt"), "two");
            var second = snapshotsA.Save(rootA, "second");

            var sync = new SyncService(new LocalFolderRemoteStore(remoteRoot));
            await sync.PushAsync(rootA, cancellationToken: TestContext.Current.CancellationToken);
            var pull = await sync.PullAsync(rootB, cancellationToken: TestContext.Current.CancellationToken);

            Assert.Contains($"commits/{second.Id}.json", pull.Downloaded);
            Assert.Contains("refs/branches/main", pull.Downloaded);
            var historyB = new HistoryService().List(rootB).Select(m => m.Id).ToArray();
            Assert.Equal([second.Id, first.Id], historyB);
        }
        finally
        {
            DeleteIfExists(rootA);
            DeleteIfExists(rootB);
            DeleteIfExists(remoteRoot);
        }
    }

    [Fact]
    public async Task Pull_DoesNotOverwriteLocalConfig()
    {
        var rootA = CreateRepository();
        var rootB = CreateRepository();
        var remoteRoot = CreateTempRoot();
        try
        {
            File.WriteAllText(Path.Combine(rootA, "a.txt"), "hello");
            new SnapshotService(CreateStore(rootA)).Save(rootA, "first");
            var configB = Path.Combine(rootB, ".drivegit", "config.json");
            File.WriteAllText(configB, "{\"marker\":\"b-local\"}");

            var sync = new SyncService(new LocalFolderRemoteStore(remoteRoot));
            await sync.PushAsync(rootA, cancellationToken: TestContext.Current.CancellationToken);
            await sync.PullAsync(rootB, cancellationToken: TestContext.Current.CancellationToken);

            Assert.Equal("{\"marker\":\"b-local\"}", File.ReadAllText(configB));
        }
        finally
        {
            DeleteIfExists(rootA);
            DeleteIfExists(rootB);
            DeleteIfExists(remoteRoot);
        }
    }

    [Fact]
    public async Task Push_WritesAllMetadataUnderDriveGitFolder()
    {
        var root = CreateRepository();
        var remoteRoot = CreateTempRoot();
        try
        {
            File.WriteAllText(Path.Combine(root, "a.txt"), "hello");
            new SnapshotService(CreateStore(root)).Save(root, "first");
            var remote = new LocalFolderRemoteStore(remoteRoot);

            await new SyncService(remote).PushAsync(root, cancellationToken: TestContext.Current.CancellationToken);

            var paths = (await remote.ListAsync(TestContext.Current.CancellationToken)).Select(e => e.RelativePath).ToList();
            Assert.NotEmpty(paths);
            Assert.All(paths, p => Assert.StartsWith(".drivegit/", p));
            Assert.Contains(".drivegit/refs/branches/main", paths);
            Assert.Contains(".drivegit/index.json", paths);
        }
        finally
        {
            DeleteIfExists(root);
            DeleteIfExists(remoteRoot);
        }
    }

    [Fact]
    public async Task Pull_SupportsLegacyRootLayout()
    {
        var rootA = CreateRepository();
        var rootB = CreateRepository();
        var remoteRoot = CreateTempRoot();
        try
        {
            File.WriteAllText(Path.Combine(rootA, "a.txt"), "hello");
            var saved = new SnapshotService(CreateStore(rootA)).Save(rootA, "first");

            foreach (var file in Directory.EnumerateFiles(Path.Combine(rootA, ".drivegit"), "*", SearchOption.AllDirectories))
            {
                var relative = Path.GetRelativePath(Path.Combine(rootA, ".drivegit"), file);
                if (relative == "config.json")
                {
                    continue;
                }

                var destination = Path.Combine(remoteRoot, relative);
                Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                File.Copy(file, destination, overwrite: true);
            }

            await new SyncService(new LocalFolderRemoteStore(remoteRoot)).PullAsync(rootB, cancellationToken: TestContext.Current.CancellationToken);

            Assert.Equal(saved.Id, new HistoryService().List(rootB).Single().Id);
        }
        finally
        {
            DeleteIfExists(rootA);
            DeleteIfExists(rootB);
            DeleteIfExists(remoteRoot);
        }
    }

    [Fact]
    public void PushPull_PropertyRoundTripsArbitraryContentToSecondMachine()
    {
        var rootA = CreateRepository();
        var rootB = CreateRepository();
        var remoteRoot = CreateTempRoot();
        try
        {
            var sync = new SyncService(new LocalFolderRemoteStore(remoteRoot));
            var snapshotsA = new SnapshotService(CreateStore(rootA));
            var fileA = Path.Combine(rootA, "file.txt");

            // Sequential: every generated case reuses the same two repos and remote.
            Gen.Byte.Array.Sample(content =>
            {
                File.WriteAllBytes(fileA, content);
                var saved = snapshotsA.Save(rootA, "property");
                sync.PushAsync(rootA).GetAwaiter().GetResult();
                sync.PullAsync(rootB).GetAwaiter().GetResult();
                new RestoreService(CreateStore(rootB), new HistoryService()).Restore(rootB, saved.Id);
                return File.ReadAllBytes(Path.Combine(rootB, "file.txt")).SequenceEqual(content);
            }, threads: 1);
        }
        finally
        {
            DeleteIfExists(rootA);
            DeleteIfExists(rootB);
            DeleteIfExists(remoteRoot);
        }
    }

    [Fact]
    public async Task Push_ReportsProgressForEveryUpload()
    {
        var root = CreateRepository();
        var remoteRoot = CreateTempRoot();
        try
        {
            File.WriteAllText(Path.Combine(root, "a.txt"), "hello");
            new SnapshotService(CreateStore(root)).Save(root, "first");
            var sync = new SyncService(new LocalFolderRemoteStore(remoteRoot));
            var progress = new CollectingProgress<SyncProgress>();

            var result = await sync.PushAsync(root, progress, TestContext.Current.CancellationToken);

            Assert.Equal(result.Uploaded, progress.Items.Select(p => p.RelativePath).ToArray());
            Assert.All(progress.Items, p => Assert.Equal(SyncDirection.Push, p.Direction));
            Assert.All(progress.Items, p => Assert.Equal(progress.Items.Count, p.Total));
            Assert.Equal(Enumerable.Range(1, progress.Items.Count), progress.Items.Select(p => p.Current));
        }
        finally
        {
            DeleteIfExists(root);
            DeleteIfExists(remoteRoot);
        }
    }

    [Fact]
    public async Task Pull_ReportsProgressForEveryDownload()
    {
        var rootA = CreateRepository();
        var rootB = CreateRepository();
        var remoteRoot = CreateTempRoot();
        try
        {
            File.WriteAllText(Path.Combine(rootA, "a.txt"), "hello");
            new SnapshotService(CreateStore(rootA)).Save(rootA, "first");
            var sync = new SyncService(new LocalFolderRemoteStore(remoteRoot));
            await sync.PushAsync(rootA, cancellationToken: TestContext.Current.CancellationToken);
            var progress = new CollectingProgress<SyncProgress>();

            var result = await sync.PullAsync(rootB, progress, TestContext.Current.CancellationToken);

            Assert.Equal(result.Downloaded, progress.Items.Select(p => p.RelativePath).ToArray());
            Assert.All(progress.Items, p => Assert.Equal(SyncDirection.Pull, p.Direction));
            Assert.All(progress.Items, p => Assert.Equal(progress.Items.Count, p.Total));
            Assert.Equal(Enumerable.Range(1, progress.Items.Count), progress.Items.Select(p => p.Current));
        }
        finally
        {
            DeleteIfExists(rootA);
            DeleteIfExists(rootB);
            DeleteIfExists(remoteRoot);
        }
    }

    private sealed class CollectingProgress<T> : IProgress<T>
    {
        public List<T> Items { get; } = [];

        public void Report(T value) => Items.Add(value);
    }

    private static ObjectStore CreateStore(string root) =>
        new(Path.Combine(root, ".drivegit", "objects"));

    private static string CreateTempRoot() =>
        Path.Combine(Path.GetTempPath(), "drivegit-sync-tests-" + Guid.NewGuid().ToString("N"));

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
