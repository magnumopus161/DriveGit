using System.Text;
using System.Text.Json;
using CsCheck;
using DriveGit.Core;

namespace DriveGit.Tests;

public class SnapshotServiceTests
{
    [Fact]
    public void Save_CreatesManifestRefAndIndex()
    {
        var root = CreateRepository();
        try
        {
            File.WriteAllText(Path.Combine(root, "a.txt"), "hello");
            Directory.CreateDirectory(Path.Combine(root, "sub"));
            File.WriteAllText(Path.Combine(root, "sub", "b.txt"), "world");

            var manifest = new SnapshotService(CreateStore(root)).Save(root, "first snapshot");

            Assert.Equal("main", manifest.Branch);
            Assert.Null(manifest.Parent);
            Assert.Equal("first snapshot", manifest.Message);
            Assert.Equal(ObjectStore.ComputeHash(Encoding.UTF8.GetBytes("hello")), manifest.Entries["a.txt"]);
            Assert.Equal(ObjectStore.ComputeHash(Encoding.UTF8.GetBytes("world")), manifest.Entries["sub/b.txt"]);
            Assert.DoesNotContain(manifest.Entries.Keys, k => k.StartsWith(".drivegit/", StringComparison.Ordinal));

            var commitPath = Path.Combine(root, ".drivegit", "commits", manifest.Id + ".json");
            Assert.True(File.Exists(commitPath));
            using var commitDoc = JsonDocument.Parse(File.ReadAllText(commitPath));
            Assert.Equal(manifest.Id, commitDoc.RootElement.GetProperty("id").GetString());
            Assert.Equal("main", commitDoc.RootElement.GetProperty("branch").GetString());

            var refPath = Path.Combine(root, ".drivegit", "refs", "branches", "main");
            Assert.Equal(manifest.Id, File.ReadAllText(refPath).Trim());

            using var indexDoc = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, ".drivegit", "index.json")));
            Assert.Equal(manifest.Id, indexDoc.RootElement.GetProperty("head").GetString());
            Assert.Equal(2, indexDoc.RootElement.GetProperty("entries").EnumerateObject().Count());
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Save_SecondSaveLinksParent()
    {
        var root = CreateRepository();
        try
        {
            File.WriteAllText(Path.Combine(root, "a.txt"), "one");
            var service = new SnapshotService(CreateStore(root));
            var first = service.Save(root, "first");

            File.WriteAllText(Path.Combine(root, "a.txt"), "two");
            var second = service.Save(root, "second");

            Assert.Equal(first.Id, second.Parent);
            Assert.NotEqual(first.Id, second.Id);
            Assert.Equal(ObjectStore.ComputeHash(Encoding.UTF8.GetBytes("two")), second.Entries["a.txt"]);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Save_PropertyStoresArbitraryContent()
    {
        var root = CreateRepository();
        try
        {
            var store = CreateStore(root);
            var service = new SnapshotService(store);
            var filePath = Path.Combine(root, "file.txt");

            // Sequential: every generated case rewrites the same working file.
            Gen.Byte.Array.Sample(content =>
            {
                File.WriteAllBytes(filePath, content);
                var manifest = service.Save(root, "property");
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
