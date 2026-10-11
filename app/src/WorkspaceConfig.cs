using System.Text;
using System.Text.Json;

namespace QwenDesktop;

internal sealed class WorkspaceSettings
{
    public List<string> Folders { get; set; } = [];
}

internal static class WorkspaceConfig
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true
    };

    public static string GetPath(string projectRoot) =>
        Path.Combine(projectRoot, "config", "workspace-folders.json");

    public static WorkspaceSettings Load(string projectRoot)
    {
        var path = GetPath(projectRoot);
        if (!File.Exists(path))
        {
            return new WorkspaceSettings();
        }

        var settings = JsonSerializer.Deserialize<WorkspaceSettings>(File.ReadAllText(path), JsonOptions)
            ?? new WorkspaceSettings();
        settings.Folders ??= [];
        return settings;
    }

    public static void Save(string projectRoot, IEnumerable<string> folders)
    {
        var configDirectory = Path.Combine(projectRoot, "config");
        Directory.CreateDirectory(configDirectory);

        var normalized = folders
            .Where(folder => !string.IsNullOrWhiteSpace(folder))
            .Select(folder => Path.GetFullPath(folder))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        var json = JsonSerializer.Serialize(new WorkspaceSettings { Folders = normalized }, JsonOptions);
        var target = GetPath(projectRoot);
        var temporary = target + ".tmp";
        File.WriteAllText(temporary, json + Environment.NewLine, new UTF8Encoding(false));
        File.Move(temporary, target, true);
    }

    public static string ValidateFolder(string folder)
    {
        if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder))
        {
            throw new DirectoryNotFoundException($"Folder does not exist: {folder}");
        }

        var fullPath = Path.GetFullPath(folder);
        var root = Path.GetPathRoot(fullPath);
        if (!string.IsNullOrEmpty(root) && string.Equals(
                fullPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
                root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
                StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("For safety, share a specific folder instead of an entire drive.");
        }

        return fullPath;
    }
}
