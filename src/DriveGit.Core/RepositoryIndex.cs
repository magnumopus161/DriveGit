using System.Text.Json;

namespace DriveGit.Core;

/// <summary>
/// Staging area persisted in <c>.drivegit/index.json</c>. Legacy files using
/// the old <c>entries</c> key are read as <see cref="Staged"/>.
/// </summary>
public sealed record RepositoryIndex(
    string? Branch,
    string? Head,
    IReadOnlyDictionary<string, string> Staged)
{
    public static RepositoryIndex Load(string driveGitDir)
    {
        ArgumentNullException.ThrowIfNull(driveGitDir);
        var path = Path.Combine(driveGitDir, "index.json");
        if (!File.Exists(path))
        {
            return new RepositoryIndex(null, null, new Dictionary<string, string>());
        }

        using var document = JsonDocument.Parse(File.ReadAllText(path));
        var root = document.RootElement;
        var branch = GetString(root, "branch");
        var head = GetString(root, "head");

        var staged = new Dictionary<string, string>(StringComparer.Ordinal);
        var stagedElement = default(JsonElement);
        var hasStaged = root.TryGetProperty("staged", out stagedElement)
            || root.TryGetProperty("entries", out stagedElement);
        if (hasStaged && stagedElement.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in stagedElement.EnumerateObject())
            {
                if (property.Value.ValueKind == JsonValueKind.String)
                {
                    staged[property.Name] = property.Value.GetString()!;
                }
            }
        }

        return new RepositoryIndex(branch, head, staged);
    }

    public void Save(string driveGitDir)
    {
        ArgumentNullException.ThrowIfNull(driveGitDir);
        Directory.CreateDirectory(driveGitDir);
        File.WriteAllText(
            Path.Combine(driveGitDir, "index.json"),
            JsonSerializer.Serialize(new { branch = Branch, head = Head, staged = Staged }) + Environment.NewLine);
    }

    private static string? GetString(JsonElement root, string propertyName) =>
        root.TryGetProperty(propertyName, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
}
