using AfterReboot.Core.Events;

namespace AfterReboot.Core.Tests;

/// <summary>Builds synthetic events shaped like the real ones.</summary>
internal static class EventFactory
{
    public static readonly DateTime Day = new(2026, 11, 3, 0, 0, 0, DateTimeKind.Utc);

    public static LogEvent Ev(string provider, int id, DateTime time, params (string Key, string Value)[] data) =>
        new("System", provider, id, time, 4,
            data.ToDictionary(d => d.Key, d => d.Value, StringComparer.OrdinalIgnoreCase),
            [.. data.Select(d => d.Value)]);

    public static LogEvent Boot(DateTime time) => Ev(Providers.KernelGeneral, Providers.OsStarted, time);

    public static LogEvent BootKind(DateTime time, int type) => Ev(Providers.KernelBoot, Providers.BootType, time, ("BootType", type.ToString()));

    public static LogEvent OsShutdown(DateTime time) => Ev(Providers.KernelGeneral, Providers.OsShutdown, time);

    public static LogEvent Initiation(DateTime time, string process, string reasonCode, string type = "restart", string comment = "", string user = @"PC\user") =>
        Ev(Providers.User32, Providers.ShutdownInitiated, time,
            ("param1", process + " (PC)"), ("param2", "PC"), ("param3", "reason text"), ("param4", reasonCode),
            ("param5", type), ("param6", comment), ("param7", user));

    public static LogEvent KernelPower41(DateTime time, int bugcheck = 0, string powerButton = "0", string sleep = "0") =>
        Ev(Providers.KernelPower, Providers.UncleanReboot, time,
            ("BugcheckCode", bugcheck.ToString()), ("BugcheckParameter1", "0xffffd916b92e302d"), ("BugcheckParameter2", "0x0"),
            ("BugcheckParameter3", "0xfffff807d3f791f9"), ("BugcheckParameter4", "0x2"), ("SleepInProgress", sleep),
            ("PowerButtonTimestamp", powerButton), ("LongPowerButtonPressDetected", "false"), ("WHEABootErrorCount", "0"));

    /// <summary>Real binary data of an event 6008: local 06:20:25.184 and UTC 04:20:25.184 on 2026-11-03.</summary>
    public const string Binary6008 =
        "EA070B0002000300060014001900B800EA070B0002000300040014001900B800600900003C000000010000006009000001000000B00400000000000000000000";

    public static LogEvent Unexpected6008(DateTime time) =>
        new("System", Providers.EventLog, Providers.UnexpectedShutdown, time, 2,
            new Dictionary<string, string>(), ["6:20:25", "03.11.2026"], Binary6008);

    public static LogEvent WerBugCheck(DateTime time) =>
        Ev(Providers.WerSystem, Providers.BugCheckReport, time,
            ("param1", "0x00000050 (0xffffd916b92e302d, 0x0000000000000000, 0xfffff807d3f791f9, 0x0000000000000002)"),
            ("param2", @"C:\WINDOWS\Minidump\110126-11796-01.dmp"),
            ("param3", "d2486e75-14e4-4819-9cce-1cf9f2384d09"));

    public static LogEvent UpdateInstalled(DateTime time, string title) =>
        Ev(Providers.WindowsUpdate, Providers.UpdateInstalled, time, ("updateTitle", title));
}
