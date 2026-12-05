namespace DriveGit.Core;

/// <summary>
/// Immutable record of one snapshot. <see cref="Id"/> is the SHA-256 of the
/// canonical manifest JSON (every field except <c>id</c> itself).
/// </summary>
public sealed record CommitManifest(
    string Id,
    string? Parent,
    string Branch,
    DateTimeOffset Timestamp,
    string Message,
    IReadOnlyDictionary<string, string> Entries);
