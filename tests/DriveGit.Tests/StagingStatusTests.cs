using System.Text;
using CsCheck;
using DriveGit.Core;

namespace DriveGit.Tests;

public class StagingStatusTests
{
    [Fact]
    public void StageAllThenCommit_CreatesSnapshotFromStagedOnly()
    {
        var root = CreateRepository();
        try
        {
            File.WriteAllText(Path.Combine(root, "a.txt"), "one");
            File.WriteAllText(Path.Combine(root, "b.txt"), "world");
            var staging = new StagingService(CreateStore(root));
            var snapshots = new SnapshotService(CreateStore(root));

            var staged = staging.Stage(root, ["."]);
            Assert.Equal(2, staged.Count);

            File.WriteAllText(Path.Combine(root, "a.txt"), "two");
            File.WriteAllText(Path.Combine(root, "c.txt"), "unstaged new");

            var manifest = snapshots.CommitStaged(root, "first");

            Assert.Equal(ObjectStore.ComputeHash(Encoding.UTF8.GetBytes("one")), manifest.Entries["a.txt"]);
            Assert.Equal(ObjectStore.ComputeHash(Encoding.UTF8.GetBytes("world")), manifest.Entries["b.txt"]);
            Assert.False(manifest.Entries.ContainsKey("c.txt"));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Commit_WithoutStagingThrows()
    {
        var root = CreateRepository();
        try
        {
            var snapshots = new SnapshotService(CreateStore(root));

            Assert.Throws<InvalidOperationException>(() => snapshots.CommitStaged(root, "empty"));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Stage_SpecificFileOnlyStagesThatFile()
    {
        var root = CreateRepository();
        try
        {
            File.WriteAllText(Path.Combine(root, "a.txt"), "one");
            File.WriteAllText(Path.Combine(root, "b.txt"), "world");

            var staged = new StagingService(CreateStore(root)).Stage(root, ["a.txt"]);
            var manifest = new SnapshotService(CreateStore(root)).CommitStaged(root, "only a");

            Assert.Single(staged);
            Assert.Equal(["a.txt"], manifest.Entries.Keys.ToArray());
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Stage_DotAfterDeleteRemovesEntry()
    {
        var root = CreateRepository();
        try
        {
            File.WriteAllText(Path.Combine(root, "a.txt"), "one");
            File.WriteAllText(Path.Combine(root, "b.txt"), "world");
            var snapshots = new SnapshotService(CreateStore(root));
            var first = snapshots.Save(root, "first");

            File.Delete(Path.Combine(root, "b.txt"));
            new StagingService(CreateStore(root)).Stage(root, ["."]);
            var second = snapshots.CommitStaged(root, "second");

            Assert.Equal(first.Id, second.Parent);
            Assert.Equal(["a.txt"], second.Entries.Keys.ToArray());
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Status_ReportsStagedAndUnstagedChanges()
    {
        var root = CreateRepository();
        try
        {
            File.WriteAllText(Path.Combine(root, "a.txt"), "one");
            File.WriteAllText(Path.Combine(root, "b.txt"), "world");
            var snapshots = new SnapshotService(CreateStore(root));
            snapshots.Save(root, "first");

            File.WriteAllText(Path.Combine(root, "a.txt"), "two");
            new StagingService(CreateStore(root)).Stage(root, ["a.txt"]);
            File.WriteAllText(Path.Combine(root, "a.txt"), "three");
            File.Delete(Path.Combine(root, "b.txt"));
            File.WriteAllText(Path.Combine(root, "c.txt"), "new");

            var status = new StatusService().GetStatus(root);

            Assert.False(status.IsClean);
            Assert.Equal(["a.txt"], status.StagedModified);
            Assert.Empty(status.StagedAdded);
            Assert.Empty(status.StagedDeleted);
            Assert.Equal(["a.txt"], status.UnstagedModified);
            Assert.Equal(["b.txt"], status.UnstagedDeleted);
            Assert.Equal(["c.txt"], status.UnstagedAdded);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Status_CleanAfterSave()
    {
        var root = CreateRepository();
        try
        {
            File.WriteAllText(Path.Combine(root, "a.txt"), "one");
            var saved = new SnapshotService(CreateStore(root)).Save(root, "first");

            var status = new StatusService().GetStatus(root);

            Assert.True(status.IsClean);
            Assert.Equal(saved.Id, status.Head);
            Assert.Equal("main", status.Branch);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void StageCommit_PropertyRoundTripsArbitraryContent()
    {
        var root = CreateRepository();
        try
        {
            var store = CreateStore(root);
            var staging = new StagingService(store);
            var snapshots = new SnapshotService(store);
            var filePath = Path.Combine(root, "file.txt");

            // Sequential: every generated case reuses the same working file.
            Gen.Byte.Array.Sample(content =>
            {
                File.WriteAllBytes(filePath, content);
                staging.Stage(root, ["file.txt"]);
                File.WriteAllBytes(filePath, Encoding.UTF8.GetBytes("junk"));
                var manifest = snapshots.CommitStaged(root, "property");
                var hash = manifest.Entries["file.txt"];
                return hash == ObjectStore.ComputeHash(content)
                    && store.Read(hash).SequenceEqual(content);
            }, threads: 1);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static ObjectStore CreateStore(string root) =>
        new(Path.Combine(root, ".drivegit", "objects"));

    private static string CreateRepository()
    {
        var root = Path.Combine(Path.GetTempPath(), "drivegit-tests-" + Guid.NewGuid().ToString("N"));
        var driveGitDir = Path.Combine(root, ".drivegit");
        Directory.CreateDirectory(Path.Combine(driveGitDir, "objects"));
        Directory.CreateDirectory(Path.Combine(driveGitDir, "commits"));
        Directory.CreateDirectory(Path.Combine(driveGitDir, "refs", "branches"));
        File.WriteAllText(Path.Combine(driveGitDir, "HEAD"), "main\n");
        File.WriteAllText(Path.Combine(driveGitDir, "refs", "branches", "main"), string.Empty);
        File.WriteAllText(Path.Combine(driveGitDir, "index.json"), "{}\n");
        return root;
    }
}
