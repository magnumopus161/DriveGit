namespace DriveGit.Core;

/// <summary>Validation shared by every remote-store backend for relative paths.</summary>
public static class RemotePathValidator
{
    public static void Validate(string relativePath)
    {
        ArgumentNullException.ThrowIfNull(relativePath);
        if (string.IsNullOrWhiteSpace(relativePath) || Path.IsPathRooted(relativePath))
        {
            throw new ArgumentException("Remote path must be a non-empty relative path.", nameof(relativePath));
        }

        var segments = relativePath.Split('/', '\\');
        if (segments.Any(s => s.Length == 0 || s == "." || s == ".."))
        {
            throw new ArgumentException($"Remote path '{relativePath}' is not a valid relative path.", nameof(relativePath));
        }
    }
}
