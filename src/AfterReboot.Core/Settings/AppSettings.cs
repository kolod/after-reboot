using System.Text.Json;
using System.Text.Json.Serialization;

namespace AfterReboot.Core.Settings;

/// <summary>Which boots open the window automatically at sign-in.</summary>
public enum StartupDisplay
{
    EveryBoot,
    NotableOnly,
    CrashesOnly,
}

public sealed record AppSettings
{
    public StartupDisplay StartupDisplay { get; init; } = StartupDisplay.EveryBoot;

    /// <summary>The boot whose report was last shown at sign-in, so a second sign-in does not show it again.</summary>
    public DateTime? LastShownBootUtc { get; init; }

    public int HistoryDays { get; init; } = 60;

    /// <summary>"auto", "uk" or "en".</summary>
    public string Language { get; init; } = "auto";
}

public static class AppPaths
{
    public static string DataFolder { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AfterReboot");

    public static string SettingsFile => Path.Combine(DataFolder, "settings.json");

    public static string SymbolCache => Path.Combine(DataFolder, "Symbols");
}

public sealed class SettingsStore(string path)
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public SettingsStore()
        : this(AppPaths.SettingsFile)
    {
    }

    public AppSettings Load()
    {
        try
        {
            return File.Exists(path)
                ? JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(path), Options) ?? new AppSettings()
                : new AppSettings();
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            return new AppSettings();
        }
    }

    public void Save(AppSettings settings)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(settings, Options));
        File.Move(temp, path, overwrite: true);
    }
}
