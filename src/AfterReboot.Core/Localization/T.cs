using System.Globalization;

namespace AfterReboot.Core.Localization;

/// <summary>UI text lookup. Ukrainian and English; the Windows display language decides unless the user picks one.</summary>
public static class T
{
    private static IReadOnlyDictionary<string, string> _current = Strings.En;

    public static string Language { get; private set; } = "en";

    public static void SetLanguage(string? preference)
    {
        var language = preference is "uk" or "en"
            ? preference
            : CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "uk" ? "uk" : "en";
        Language = language;
        _current = language == "uk" ? Strings.Uk : Strings.En;
    }

    public static string Get(string key) =>
        _current.TryGetValue(key, out var text) ? text
        : Strings.En.TryGetValue(key, out var fallback) ? fallback
        : key;

    public static string F(string key, params object?[] args) =>
        string.Format(CultureInfo.CurrentCulture, Get(key), args);

    public static string Time(DateTime utc) =>
        DateTime.SpecifyKind(utc, DateTimeKind.Utc).ToLocalTime().ToString("dd.MM.yyyy HH:mm:ss", CultureInfo.CurrentCulture);

    public static string ShortTime(DateTime utc) =>
        DateTime.SpecifyKind(utc, DateTimeKind.Utc).ToLocalTime().ToString("dd.MM.yyyy HH:mm", CultureInfo.CurrentCulture);

    public static string Duration(TimeSpan span)
    {
        if (span < TimeSpan.Zero)
        {
            span = TimeSpan.Zero;
        }

        if (span.TotalDays >= 1)
        {
            return F("Dur_DaysHours", (int)span.TotalDays, span.Hours);
        }

        return span.TotalHours >= 1 ? F("Dur_HoursMinutes", (int)span.TotalHours, span.Minutes) : F("Dur_Minutes", Math.Max(0, span.Minutes));
    }

    public static string Size(long bytes) => bytes switch
    {
        >= 1L << 30 => F("Size_GB", bytes / (double)(1L << 30)),
        >= 1L << 20 => F("Size_MB", bytes / (double)(1L << 20)),
        _ => F("Size_KB", Math.Max(1, bytes / 1024)),
    };

    public static string Level(int level) => level switch
    {
        1 => Get("Level_Critical"),
        2 => Get("Level_Error"),
        3 => Get("Level_Warning"),
        _ => Get("Level_Info"),
    };
}
