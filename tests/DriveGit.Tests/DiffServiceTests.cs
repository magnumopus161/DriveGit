using CsCheck;
using DriveGit.Core;

namespace DriveGit.Tests;

public class DiffServiceTests
{
    [Fact]
    public void Compare_ReportsAddedRemovedChanged()
    {
        var root = CreateRepository();
        try
        {
            File.WriteAllText(Path.Combine(root, "a.txt"), "one");
            File.WriteAllText(Path.Combine(root, "b.txt"), "world");
            File.WriteAllText(Path.Combine(root, "c.txt"), "gone");
            var snapshots = new SnapshotService(CreateStore(root));
            var first = snapshots.Save(root, "first");

            File.WriteAllText(Path.Combine(root, "a.txt"), "two");
            File.Delete(Path.Combine(root, "c.txt"));
            File.WriteAllText(Path.Combine(root, "d.txt"), "new");
            var second = snapshots.Save(root, "second");

            var diff = new DiffService(new HistoryService()).Compare(root, first.Id, second.Id);

            Assert.Equal(["d.txt"], diff.Added);
            Assert.Equal(["c.txt"], diff.Removed);
            Assert.Equal(["a.txt"], diff.Changed);
            Assert.Equal(1, diff.UnchangedCount);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Compare_SameSnapshotHasNoDifferences()
    {
        var root = CreateRepository();
        try
        {
            File.WriteAllText(Path.Combine(root, "a.txt"), "one");
            var saved = new SnapshotService(CreateStore(root)).Save(root, "only");

            var diff = new DiffService(new HistoryService()).Compare(root, saved.Id, saved.Id);

            Assert.Empty(diff.Added);
            Assert.Empty(diff.Removed);
            Assert.Empty(diff.Changed);
            Assert.Equal(1, diff.UnchangedCount);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Compare_PropertyAlwaysReportsChangedWhenContentDiffers()
    {
        var root = CreateRepository();
        try
        {
            var snapshots = new SnapshotService(CreateStore(root));
            var diffs = new DiffService(new HistoryService());
            var filePath = Path.Combine(root, "file.txt");

            // Sequential: every generated case reuses the same working file.
            Gen.String.Sample(text =>
            {
                File.WriteAllText(filePath, text);
                var from = snapshots.Save(root, "from");
                File.WriteAllText(filePath, text + "!");
                var to = snapshots.Save(root, "to");

                var diff = diffs.Compare(root, from.Id, to.Id);
                return diff.Changed.Contains("file.txt")
                    && diff.Added.Count == 0
                    && diff.Removed.Count == 0;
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
