using System.Text;
using System.Text.Json;

namespace QwenDesktop;

internal sealed class DesktopPreferences
{
    public int ContextSize { get; set; } = 307200;
}

internal static class DesktopSettings
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true
    };

    public static string GetPath(string projectRoot) =>
        Path.Combine(projectRoot, "config", "desktop-settings.json");

    public static DesktopPreferences Load(string projectRoot)
    {
        var path = GetPath(projectRoot);
        if (!File.Exists(path))
        {
            return new DesktopPreferences();
        }

        var preferences = JsonSerializer.Deserialize<DesktopPreferences>(File.ReadAllText(path), JsonOptions)
            ?? new DesktopPreferences();
        if (preferences.ContextSize < 4096 || preferences.ContextSize > 1048576)
        {
            preferences.ContextSize = 307200;
        }

        return preferences;
    }

    public static void Save(string projectRoot, DesktopPreferences preferences)
    {
        var configDirectory = Path.Combine(projectRoot, "config");
        Directory.CreateDirectory(configDirectory);
        var target = GetPath(projectRoot);
        var temporary = target + ".tmp";
        var json = JsonSerializer.Serialize(preferences, JsonOptions);
        File.WriteAllText(temporary, json + Environment.NewLine, new UTF8Encoding(false));
        File.Move(temporary, target, true);
    }
}
