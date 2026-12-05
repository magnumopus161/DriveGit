using System.Text.Json;
using System.Text.Json.Serialization;

namespace DriveGit.Core;

/// <summary>
/// Machine-local repository settings stored in <c>.drivegit/config.json</c>.
/// This file is never synced to the remote.
/// </summary>
public sealed record RepositoryConfig(
    [property: JsonPropertyName("version")] int Version = 1,
    [property: JsonPropertyName("defaultBranch")] string DefaultBranch = "main",
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    [property: JsonPropertyName("remoteFolderId")] string? RemoteFolderId = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    [property: JsonPropertyName("localRemotePath")] string? LocalRemotePath = null)
{
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    public static RepositoryConfig Load(string driveGitDir)
    {
        ArgumentNullException.ThrowIfNull(driveGitDir);
        var path = Path.Combine(driveGitDir, "config.json");
        if (!File.Exists(path))
        {
            return new RepositoryConfig();
        }

        return JsonSerializer.Deserialize<RepositoryConfig>(File.ReadAllText(path), JsonOptions)
            ?? new RepositoryConfig();
    }

    public void Save(string driveGitDir)
    {
        ArgumentNullException.ThrowIfNull(driveGitDir);
        Directory.CreateDirectory(driveGitDir);
        File.WriteAllText(
            Path.Combine(driveGitDir, "config.json"),
            JsonSerializer.Serialize(this, JsonOptions) + Environment.NewLine);
    }
}
