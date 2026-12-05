using System.Text;
using CsCheck;
using DriveGit.Core;

namespace DriveGit.Tests;

public class ObjectStoreTests
{
    [Fact]
    public void ComputeHash_KnownVectorHello()
    {
        var hash = ObjectStore.ComputeHash(Encoding.UTF8.GetBytes("hello"));

        Assert.Equal("2cf24dba5fb0a30e26e83b2ac5b9e29e1b161e5c1fa7425e73043362938b9824", hash);
    }

    [Fact]
    public void Store_PropertyRoundTripsAndDeduplicates()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "drivegit-tests-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new ObjectStore(tempDir);

            // Sequential: every generated case writes into the same temp directory.
            Gen.Byte.Array.Sample(content =>
            {
                var hash = store.Store(content);
                return hash == ObjectStore.ComputeHash(content)
                    && store.Exists(hash)
                    && store.Read(hash).SequenceEqual(content)
                    && store.Store(content) == hash;
            }, threads: 1);
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    [Fact]
    public void PathFor_PropertyUsesTwoCharPrefixLayout()
    {
        var store = new ObjectStore(Path.Combine(Path.GetTempPath(), "drivegit-tests-unused"));

        Gen.Byte.Array.Sample(content =>
        {
            var hash = ObjectStore.ComputeHash(content);
            var path = store.PathFor(hash);
            return path.EndsWith(Path.Combine(hash[..2], hash[2..]), StringComparison.Ordinal)
                && Path.GetFileName(path).Length == 62;
        });
    }
}
