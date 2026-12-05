using System.Text;
using CsCheck;
using DriveGit.Core;

namespace DriveGit.Tests;

public class HistoryRestoreTests
{
    [Fact]
    public void List_ReturnsNewestFirstFollowingParents()
    {
        var root = CreateRepository();
        try
        {
            var snapshots = new SnapshotService(CreateStore(root));
            File.WriteAllText(Path.Combine(root, "a.txt"), "one");
            var first = snapshots.Save(root, "first");
            File.WriteAllText(Path.Combine(root, "a.txt"), "two");
            var second = snapshots.Save(root, "second");
            File.WriteAllText(Path.Combine(root, "a.txt"), "three");
            var third = snapshots.Save(root, "third");

            var history = new HistoryService().List(root);

            Assert.Equal(new[] { third.Id, second.Id, first.Id }, history.Select(m => m.Id).ToArray());
            Assert.Equal(new string?[] { second.Id, first.Id, null }, history.Select(m => m.Parent).ToArray());
            Assert.All(history, m => Assert.Equal("main", m.Branch));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Load_ReturnsManifestById()
    {
        var root = CreateRepository();
        try
        {
            File.WriteAllText(Path.Combine(root, "a.txt"), "hello");
            var saved = new SnapshotService(CreateStore(root)).Save(root, "first");

            var loaded = new HistoryService().Load(root, saved.Id);

            Assert.Equal(saved.Id, loaded.Id);
            Assert.Equal(saved.Parent, loaded.Parent);
            Assert.Equal(saved.Branch, loaded.Branch);
            Assert.Equal(saved.Message, loaded.Message);
            Assert.Equal(saved.Entries, loaded.Entries);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void List_CorruptCycleThrows()
    {
        var root = CreateRepository();
        try
        {
            var idA = new string('a', 64);
            var idB = new string('b', 64);
            WriteFakeManifest(root, idA, idB);
            WriteFakeManifest(root, idB, idA);
            File.WriteAllText(Path.Combine(root, ".drivegit", "refs", "branches", "main"), idA + "\n");

            Assert.Throws<InvalidOperationException>(() => new HistoryService().List(root));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Restore_RevertsModifiedAddedAndDeletedFiles()
    {
        var root = CreateRepository();
        try
        {
            Directory.CreateDirectory(Path.Combine(root, "sub"));
            File.WriteAllText(Path.Combine(root, "a.txt"), "one");
            File.WriteAllText(Path.Combine(root, "sub", "b.txt"), "world");
            var snapshots = new SnapshotService(CreateStore(root));
            var first = snapshots.Save(root, "first");

            File.WriteAllText(Path.Combine(root, "a.txt"), "two");
            File.WriteAllText(Path.Combine(root, "c.txt"), "added later");
            var second = snapshots.Save(root, "second");
            File.Delete(Path.Combine(root, "sub", "b.txt"));

            var restored = new RestoreService(CreateStore(root), new HistoryService()).Restore(root, first.Id);

            Assert.Equal(first.Id, restored.Id);
            Assert.Equal("one", File.ReadAllText(Path.Combine(root, "a.txt")));
            Assert.Equal("world", File.ReadAllText(Path.Combine(root, "sub", "b.txt")));
            Assert.False(File.Exists(Path.Combine(root, "c.txt")));

            // Restore touches the working tree only: branch ref still points at second.
            var refPath = Path.Combine(root, ".drivegit", "refs", "branches", "main");
            Assert.Equal(second.Id, File.ReadAllText(refPath).Trim());
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Restore_PropertyRoundTripsArbitraryContent()
    {
        var root = CreateRepository();
        try
        {
            var store = CreateStore(root);
            var snapshots = new SnapshotService(store);
            var restore = new RestoreService(store, new HistoryService());
            var filePath = Path.Combine(root, "file.txt");

            // Sequential: every generated case reuses the same working file.
            Gen.Byte.Array.Sample(content =>
            {
                File.WriteAllBytes(filePath, content);
                var saved = snapshots.Save(root, "property");
                File.WriteAllBytes(filePath, Encoding.UTF8.GetBytes("junk"));
                restore.Restore(root, saved.Id);
                return File.ReadAllBytes(filePath).SequenceEqual(content);
            }, threads: 1);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void ResolveId_UniquePrefixResolves()
    {
        var root = CreateRepository();
        try
        {
            var idA = "aaaa" + new string('b', 60);
            var idB = "aaaa" + new string('c', 60);
            WriteFakeManifest(root, idA, "parent");
            WriteFakeManifest(root, idB, "parent");

            Assert.Equal(idA, new HistoryService().ResolveId(root, "aaaab"));
            Assert.Equal(idB, new HistoryService().ResolveId(root, idB));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void ResolveId_AmbiguousPrefixThrows()
    {
        var root = CreateRepository();
        try
        {
            WriteFakeManifest(root, "aaaa" + new string('b', 60), "parent");
            WriteFakeManifest(root, "aaaa" + new string('c', 60), "parent");

            Assert.Throws<InvalidOperationException>(() => new HistoryService().ResolveId(root, "aaaa"));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void ResolveId_UnknownPrefixThrows()
    {
        var root = CreateRepository();
        try
        {
            WriteFakeManifest(root, "aaaa" + new string('b', 60), "parent");

            Assert.Throws<InvalidOperationException>(() => new HistoryService().ResolveId(root, "ffffffff"));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void ResolveId_TooShortPrefixThrows()
    {
        var root = CreateRepository();
        try
        {
            Assert.Throws<ArgumentException>(() => new HistoryService().ResolveId(root, "abc"));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static void WriteFakeManifest(string root, string id, string parent)
    {
        var json = "{\"id\":\"" + id + "\",\"parent\":\"" + parent
            + "\",\"branch\":\"main\",\"timestamp\":\"2026-01-01T00:00:00+00:00\",\"message\":\"fake\",\"entries\":{}}";
        File.WriteAllText(Path.Combine(root, ".drivegit", "commits", id + ".json"), json);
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
