using System.Buffers.Binary;
using System.Globalization;
using System.Text.RegularExpressions;
using AfterReboot.Core.Events;

namespace AfterReboot.Core.Analysis;

/// <summary>
/// Splits the event history into boots and decides, for each boot, how the session before it ended.
/// Pure logic over <see cref="LogEvent"/>s so it can be tested without the event log.
/// </summary>
public static partial class RebootAnalyzer
{
    /// <summary>Events written by the new boot about the previous one (41, 6008, WER 1001) arrive within this time.</summary>
    private static readonly TimeSpan CrashReportWindow = TimeSpan.FromMinutes(30);

    /// <summary>Boot markers closer than this are the same boot (Kernel-General 12 and Kernel-Boot 27).</summary>
    private static readonly TimeSpan SameBootTolerance = TimeSpan.FromMinutes(2);

    /// <summary>A crash this soon after a restart request means Windows hung while shutting down.</summary>
    private static readonly TimeSpan HangWindow = TimeSpan.FromMinutes(30);

    /// <summary>A shutdown followed by a boot within this time was a restart.</summary>
    private static readonly TimeSpan RestartGap = TimeSpan.FromMinutes(5);

    private static readonly HashSet<string> UpdateProcesses = new(StringComparer.OrdinalIgnoreCase)
    {
        "TrustedInstaller.exe", "TiWorker.exe", "MoUsoCoreWorker.exe", "MoNotificationUx.exe", "UsoClient.exe",
        "wuauclt.exe", "MusNotification.exe", "MusNotificationUx.exe", "SetupHost.exe", "Windows10UpgraderApp.exe",
        "UpdateOrchestrator.exe",
    };

    private static readonly string[] RestartWords =
    [
        "restart", "reboot", "перезапуст", "перезавантаж", "перезагруз", "neu starten", "neustart", "redémarr",
        "reinici", "riavvi", "再起動", "重新启动", "重新啟動", "uruchom ponownie",
    ];

    private static readonly string[] PowerOffWords =
    [
        "power off", "shutdown", "shut down", "вимкн", "выключ", "завершение работы", "ausschalten", "herunterfahren",
        "arrêt", "apagar", "spegni", "シャットダウン", "关机", "關機", "zamknij",
    ];

    [GeneratedRegex(@"0x(?<code>[0-9a-fA-F]+)\s*\((?<params>[^)]*)\)")]
    private static partial Regex BugCheckText();

    /// <summary>Boots found in the events, newest first.</summary>
    public static IReadOnlyList<BootRecord> Analyze(IReadOnlyList<LogEvent> events)
    {
        var ordered = events.OrderBy(e => e.TimeUtc).ToList();
        var markers = FindBootMarkers(ordered);
        var records = new List<BootRecord>(markers.Count);

        for (var i = 0; i < markers.Count; i++)
        {
            DateTime? previous = i > 0 ? markers[i - 1].TimeUtc : null;
            DateTime? next = i + 1 < markers.Count ? markers[i + 1].TimeUtc : null;
            records.Add(AnalyzeBoot(ordered, markers[i], previous, next));
        }

        records.Reverse();
        return records;
    }

    private sealed record BootMarker(DateTime TimeUtc, BootType Type);

    private static List<BootMarker> FindBootMarkers(List<LogEvent> ordered)
    {
        var markers = ordered
            .Where(e => e.Is(Providers.KernelGeneral, Providers.OsStarted))
            .Select(e => new BootMarker(e.TimeUtc, BootType.Cold))
            .ToList();

        foreach (var bootTypeEvent in ordered.Where(e => e.Is(Providers.KernelBoot, Providers.BootType)))
        {
            var type = int.TryParse(bootTypeEvent.Get("BootType") ?? bootTypeEvent.At(0), CultureInfo.InvariantCulture, out var t)
                ? t switch { 1 => BootType.FastStartup, 2 => BootType.ResumeFromHibernation, _ => BootType.Cold }
                : BootType.Cold;
            var nearIndex = markers.FindIndex(m => (m.TimeUtc - bootTypeEvent.TimeUtc).Duration() <= SameBootTolerance);
            if (nearIndex >= 0)
            {
                markers[nearIndex] = markers[nearIndex] with { Type = type };
            }
            else
            {
                markers.Add(new BootMarker(bootTypeEvent.TimeUtc, type));
            }
        }

        markers.Sort((a, b) => a.TimeUtc.CompareTo(b.TimeUtc));
        return markers;
    }

    private static BootRecord AnalyzeBoot(List<LogEvent> ordered, BootMarker boot, DateTime? previous, DateTime? next)
    {
        var bootTime = boot.TimeUtc;
        var sessionStart = previous ?? DateTime.MinValue;
        var before = ordered.Where(e => e.TimeUtc > sessionStart && e.TimeUtc < bootTime).ToList();

        var reportEnd = bootTime + CrashReportWindow;
        if (next is { } nextBoot && nextBoot < reportEnd)
        {
            reportEnd = nextBoot;
        }

        var after = ordered.Where(e => e.TimeUtc >= bootTime.AddSeconds(-5) && e.TimeUtc < reportEnd).ToList();

        var kernelPower41 = after.FirstOrDefault(e => e.Is(Providers.KernelPower, Providers.UncleanReboot));
        var unexpected6008 = after.FirstOrDefault(e => e.Is(Providers.EventLog, Providers.UnexpectedShutdown));
        var bugCheckReport = after.FirstOrDefault(e => e.Is(Providers.WerSystem, Providers.BugCheckReport))
            ?? after.FirstOrDefault(e => e.Is(Providers.BugCheckLegacy, Providers.BugCheckReport));

        var unclean = kernelPower41 is null ? null : ParseUnclean(kernelPower41);
        var bugCheck = ParseBugCheck(bugCheckReport, kernelPower41);
        var crashed = kernelPower41 is not null || unexpected6008 is not null || bugCheckReport is not null;

        var initiations = before
            .Where(e => e.Is(Providers.User32, Providers.ShutdownInitiated))
            .Select(ParseInitiation)
            .ToList();
        var initiation = PrimaryInitiation(initiations);
        var updateInitiated = initiation is not null && initiations
            .Where(i => i.TimeUtc >= initiation.TimeUtc.AddHours(-1))
            .Any(IsUpdateInitiation);

        var osShutdown = before.LastOrDefault(e => e.Is(Providers.KernelGeneral, Providers.OsShutdown));
        var eventLogStopped = before.LastOrDefault(e => e.Is(Providers.EventLog, Providers.EventLogStopped));
        var cleanShutdown = osShutdown is not null || eventLogStopped is not null;

        DateTime? shutdownTime;
        var isCrashTime = false;
        if (crashed)
        {
            shutdownTime = unexpected6008 is null ? null : ParseUnexpectedShutdownTime(unexpected6008);
            isCrashTime = shutdownTime is not null;
        }
        else
        {
            shutdownTime = osShutdown?.TimeUtc ?? eventLogStopped?.TimeUtc ?? initiation?.TimeUtc;
        }

        var kind = Classify(boot.Type, crashed, bugCheck, unclean, initiation, updateInitiated, cleanShutdown,
            shutdownTime, bootTime);

        return new BootRecord
        {
            BootTimeUtc = bootTime,
            BootType = boot.Type,
            Kind = kind,
            PreviousBootUtc = previous,
            ShutdownTimeUtc = shutdownTime,
            ShutdownTimeIsCrashTime = isCrashTime,
            CleanShutdownLogged = cleanShutdown,
            Initiation = initiation,
            HungDuringShutdown = crashed && initiation is not null
                && (shutdownTime is not { } crashTime || crashTime - initiation.TimeUtc <= HangWindow),
            UpdateInitiated = updateInitiated,
            BugCheck = bugCheck,
            Unclean = unclean,
            Updates = CollectUpdates(ordered, sessionStart, shutdownTime ?? bootTime, reportEnd),
            Signals = CollectSignals(before, after, sessionStart, bootTime),
        };
    }

    /// <summary>
    /// Winlogon (and wininit for ordinary restarts) logs its own 1074 right after carrying out a user's or an app's
    /// request; the request itself names the real initiator.
    /// </summary>
    private static ShutdownInitiation? PrimaryInitiation(List<ShutdownInitiation> initiations)
    {
        var last = initiations.LastOrDefault();
        if (last is null || !last.ProcessFileName.Equals("winlogon.exe", StringComparison.OrdinalIgnoreCase))
        {
            return last;
        }

        return initiations
            .Where(i => i != last && i.TimeUtc >= last.TimeUtc - TimeSpan.FromMinutes(5))
            .LastOrDefault(i => !i.ProcessFileName.Equals("winlogon.exe", StringComparison.OrdinalIgnoreCase))
            ?? last;
    }

    /// <summary>
    /// Warnings and errors of the previous session. Volmgr reports about writing the crash dump are logged during the
    /// next boot, and so are fatal hardware errors (WHEA 18): both are taken from the events after this boot.
    /// </summary>
    private static List<LogEvent> CollectSignals(List<LogEvent> before, List<LogEvent> after, DateTime sessionStart, DateTime bootTime) =>
    [
        .. before.Where(e => Providers.IsSignal(e) && e.Level is >= 1 and <= 3 && !e.IsFrom(Providers.VolMgr)
                && !(e.Is(Providers.Whea, Providers.WheaFatal) && sessionStart > DateTime.MinValue
                    && e.TimeUtc < sessionStart + CrashReportWindow))
            .Concat(after.Where(e => (e.IsFrom(Providers.VolMgr) || e.Is(Providers.Whea, Providers.WheaFatal))
                && e.TimeUtc >= bootTime && e.Level is >= 1 and <= 3))
            .OrderByDescending(e => e.TimeUtc)
            .Take(50),
    ];

    private static RebootKind Classify(
        BootType bootType,
        bool crashed,
        BugCheckInfo? bugCheck,
        UncleanShutdownInfo? unclean,
        ShutdownInitiation? initiation,
        bool updateInitiated,
        bool cleanShutdown,
        DateTime? shutdownTime,
        DateTime bootTime)
    {
        if (bootType == BootType.ResumeFromHibernation && !crashed)
        {
            return RebootKind.ResumeFromHibernation;
        }

        if (bugCheck is { Code: not 0 })
        {
            return RebootKind.BlueScreen;
        }

        if (crashed)
        {
            if (unclean?.PowerButtonPressed == true)
            {
                return RebootKind.PowerButtonForced;
            }

            return initiation is not null && IsCriticalProcessFailure(initiation)
                ? RebootKind.CriticalProcessFailure
                : RebootKind.UnexpectedShutdown;
        }

        if (initiation is not null)
        {
            if (IsCriticalProcessFailure(initiation))
            {
                return RebootKind.CriticalProcessFailure;
            }

            if (updateInitiated)
            {
                return RebootKind.WindowsUpdate;
            }

            return IsRestart(initiation, bootTime) ? RebootKind.UserRestart : RebootKind.ShutdownAndPowerOn;
        }

        if (cleanShutdown)
        {
            return bootType == BootType.Cold && shutdownTime is { } time && bootTime - time <= RestartGap
                ? RebootKind.UserRestart
                : RebootKind.ShutdownAndPowerOn;
        }

        return RebootKind.Unknown;
    }

    internal static bool IsUpdateInitiation(ShutdownInitiation initiation) =>
        initiation.Reason.IsUpdate || UpdateProcesses.Contains(initiation.ProcessFileName);

    /// <summary>Wininit restarts Windows when a critical system process (lsass, csrss, …) terminates.</summary>
    internal static bool IsCriticalProcessFailure(ShutdownInitiation initiation) =>
        initiation.ProcessFileName.Equals("wininit.exe", StringComparison.OrdinalIgnoreCase)
        && (initiation.Reason.Minor == ShutdownReasonCode.MinorUnstable || !string.IsNullOrWhiteSpace(initiation.Comment));

    private static bool IsRestart(ShutdownInitiation initiation, DateTime bootTime)
    {
        var type = initiation.ShutdownTypeText ?? "";
        if (RestartWords.Any(w => type.Contains(w, StringComparison.OrdinalIgnoreCase)))
        {
            return true;
        }

        if (PowerOffWords.Any(w => type.Contains(w, StringComparison.OrdinalIgnoreCase)))
        {
            return false;
        }

        return bootTime - initiation.TimeUtc <= RestartGap;
    }

    internal static ShutdownInitiation ParseInitiation(LogEvent e) => new(
        e.TimeUtc,
        e.GetOrAt("param1", 0) ?? "",
        NullIfEmpty(e.GetOrAt("param7", 6)),
        NullIfEmpty(e.GetOrAt("param3", 2)),
        ShutdownReasonCode.Parse(e.GetOrAt("param4", 3)),
        NullIfEmpty(e.GetOrAt("param5", 4)),
        NullIfEmpty(e.GetOrAt("param6", 5)));

    private static UncleanShutdownInfo ParseUnclean(LogEvent e) => new(
        ParseNumber(e.Get("PowerButtonTimestamp")),
        string.Equals(e.Get("LongPowerButtonPressDetected"), "true", StringComparison.OrdinalIgnoreCase),
        (int)ParseNumber(e.Get("SleepInProgress")),
        (int)ParseNumber(e.Get("WHEABootErrorCount")),
        (int)ParseNumber(e.Get("Checkpoint")));

    /// <summary>The WER report names the dump file; Kernel-Power 41 is the fallback when the report is missing.</summary>
    internal static BugCheckInfo? ParseBugCheck(LogEvent? report, LogEvent? kernelPower41)
    {
        if (report is not null)
        {
            var text = report.GetOrAt("param1", 0) ?? report.Message ?? "";
            var match = BugCheckText().Match(text);
            if (match.Success)
            {
                var code = (uint)ParseNumber("0x" + match.Groups["code"].Value);
                var parameters = match.Groups["params"].Value
                    .Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
                    .Select(ParseNumber)
                    .ToList();
                return new BugCheckInfo(code, parameters, NullIfEmpty(report.GetOrAt("param2", 1)), NullIfEmpty(report.GetOrAt("param3", 2)));
            }
        }

        if (kernelPower41 is not null)
        {
            var code = (uint)ParseNumber(kernelPower41.Get("BugcheckCode"));
            if (code != 0)
            {
                var parameters = Enumerable.Range(1, 4)
                    .Select(n => ParseNumber(kernelPower41.Get("BugcheckParameter" + n)))
                    .ToList();
                return new BugCheckInfo(code, parameters, null, null);
            }
        }

        return null;
    }

    /// <summary>
    /// Event 6008 carries the time of the unexpected shutdown as two SYSTEMTIME structures in its binary data:
    /// local time first, then UTC. The text form is localized, so the binary form is used.
    /// </summary>
    internal static DateTime? ParseUnexpectedShutdownTime(LogEvent e)
    {
        if (e.BinaryHex is not { Length: >= 64 } hex)
        {
            return null;
        }

        try
        {
            var bytes = Convert.FromHexString(hex);
            int Word(int index) => BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(16 + index * 2, 2));
            return new DateTime(Word(0), Word(1), Word(3), Word(4), Word(5), Word(6), Word(7), DateTimeKind.Utc);
        }
        catch (Exception ex) when (ex is FormatException or ArgumentOutOfRangeException)
        {
            return null;
        }
    }

    private static List<UpdateEntry> CollectUpdates(List<LogEvent> ordered, DateTime sessionStart, DateTime sessionEnd, DateTime reportEnd)
    {
        // Updates are installed before the restart and finished during the next boot; earlier ones are not related.
        var from = sessionEnd.AddHours(-24) > sessionStart ? sessionEnd.AddHours(-24) : sessionStart;
        return ordered
            .Where(e => e.TimeUtc > from && e.TimeUtc < reportEnd && e.IsFrom(Providers.WindowsUpdate)
                && e.Id is Providers.UpdateInstalled or Providers.UpdateFailed)
            .Select(e => new UpdateEntry(
                e.TimeUtc,
                e.GetOrAt("updateTitle", 0) ?? "",
                e.Id == Providers.UpdateInstalled,
                NullIfEmpty(e.Get("errorCode"))))
            .Where(u => u.Title.Length > 0 && !IsRoutineUpdate(u.Title))
            .GroupBy(u => u.Title, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.MaxBy(u => u.TimeUtc)!)
            .OrderByDescending(u => u.TimeUtc)
            .ToList();
    }

    /// <summary>
    /// Defender security intelligence (KB2267602, several times a day) and Microsoft Store app updates never need a
    /// restart and would bury the relevant updates.
    /// </summary>
    internal static bool IsRoutineUpdate(string title) =>
        title.Contains("2267602", StringComparison.Ordinal) || StoreProductUpdate().IsMatch(title);

    [GeneratedRegex(@"^[0-9A-Z]{12}-")]
    private static partial Regex StoreProductUpdate();

    internal static ulong ParseNumber(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return 0;
        }

        var trimmed = text.Trim();
        if (trimmed.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        {
            return ulong.TryParse(trimmed[2..], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var hex) ? hex : 0;
        }

        return ulong.TryParse(trimmed, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) ? value : 0;
    }

    private static string? NullIfEmpty(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
}
