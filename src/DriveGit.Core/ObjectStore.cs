using System.Security.Cryptography;

namespace DriveGit.Core;

/// <summary>
/// Content-addressable blob store. Objects are addressed by the SHA-256 of
/// their content and stored under a two-character fan-out directory:
/// <c>objects/&lt;hash[0..2]&gt;/&lt;hash[2..]&gt;</c>.
/// </summary>
public sealed class ObjectStore
{
    private readonly string _objectsDirectory;

    public ObjectStore(string objectsDirectory)
    {
        _objectsDirectory = Path.GetFullPath(objectsDirectory);
    }

    /// <summary>Compute the SHA-256 hash of <paramref name="content"/> as lowercase hex.</summary>
    public static string ComputeHash(byte[] content)
    {
        ArgumentNullException.ThrowIfNull(content);
        return Convert.ToHexStringLower(SHA256.HashData(content));
    }

    /// <summary>
    /// Store <paramref name="content"/> and return its hash. Storing identical
    /// content again is a no-op (deduplication).
    /// </summary>
    public string Store(byte[] content)
    {
        var hash = ComputeHash(content);
        var path = PathFor(hash);
        if (File.Exists(path))
        {
            return hash;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, content);
        return hash;
    }

    /// <summary>Check whether an object with <paramref name="hash"/> exists.</summary>
    public bool Exists(string hash) => File.Exists(PathFor(hash));

    /// <summary>Read the object addressed by <paramref name="hash"/>.</summary>
    public byte[] Read(string hash) => File.ReadAllBytes(PathFor(hash));

    /// <summary>Get the on-disk path for <paramref name="hash"/>.</summary>
    public string PathFor(string hash)
    {
        var normalized = NormalizeHash(hash);
        return Path.Combine(_objectsDirectory, normalized[..2], normalized[2..]);
    }

    internal static string NormalizeHash(string hash)
    {
        ArgumentNullException.ThrowIfNull(hash);
        var normalized = hash.Trim().ToLowerInvariant();
        if (normalized.Length != 64 || !normalized.All(char.IsAsciiHexDigit))
        {
            throw new ArgumentException("Object hash must be 64 hexadecimal characters.", nameof(hash));
        }

        return normalized;
    }
}
