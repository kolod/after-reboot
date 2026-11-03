using AfterReboot.Core.Events;

namespace AfterReboot.Core.Analysis;

public enum BootType
{
    Cold,
    FastStartup,
    ResumeFromHibernation,
}

/// <summary>How the session before a boot ended.</summary>
public enum RebootKind
{
    Unknown,
    WindowsUpdate,
    UserRestart,
    ShutdownAndPowerOn,
    ResumeFromHibernation,
    BlueScreen,
    CriticalProcessFailure,
    PowerButtonForced,
    UnexpectedShutdown,
}

/// <summary>A shutdown or restart request recorded by User32 event 1074.</summary>
public sealed record ShutdownInitiation(
    DateTime TimeUtc,
    string Process,
    string? User,
    string? ReasonText,
    ShutdownReasonCode Reason,
    string? ShutdownTypeText,
    string? Comment)
{
    public string ProcessFileName
    {
        get
        {
            var name = Process;
            var paren = name.LastIndexOf(" (", StringComparison.Ordinal);
            if (paren > 0)
            {
                name = name[..paren];
            }

            return Path.GetFileName(name.Trim());
        }
    }
}

public sealed record BugCheckInfo(uint Code, IReadOnlyList<ulong> Parameters, string? DumpPath, string? ReportId)
{
    public BugCheckDescriptor Descriptor => BugCheckCatalog.Describe(Code);

    public string CodeText => BugCheckCatalog.FormatCode(Code);
}

/// <summary>Details of Kernel-Power event 41, written when Windows starts after an unclean shutdown.</summary>
public sealed record UncleanShutdownInfo(
    ulong PowerButtonTimestamp,
    bool LongPowerButtonPress,
    int SleepInProgress,
    int WheaBootErrorCount,
    int Checkpoint)
{
    public bool PowerButtonPressed => PowerButtonTimestamp != 0 || LongPowerButtonPress;
}

public sealed record UpdateEntry(DateTime TimeUtc, string Title, bool Succeeded, string? ErrorCode);

public sealed record BootRecord
{
    public required DateTime BootTimeUtc { get; init; }

    public required BootType BootType { get; init; }

    public required RebootKind Kind { get; init; }

    public DateTime? PreviousBootUtc { get; init; }

    /// <summary>When the previous session ended: the recorded crash time, the clean shutdown or the request.</summary>
    public DateTime? ShutdownTimeUtc { get; init; }

    public bool ShutdownTimeIsCrashTime { get; init; }

    public bool CleanShutdownLogged { get; init; }

    public ShutdownInitiation? Initiation { get; init; }

    /// <summary>A restart or shutdown was requested, but the system went down uncleanly before it completed.</summary>
    public bool HungDuringShutdown { get; init; }

    /// <summary>The restart request (or an earlier one shortly before it) came from Windows Update.</summary>
    public bool UpdateInitiated { get; init; }

    public BugCheckInfo? BugCheck { get; init; }

    public UncleanShutdownInfo? Unclean { get; init; }

    public IReadOnlyList<UpdateEntry> Updates { get; init; } = [];

    /// <summary>Hardware and driver warnings logged during the previous session.</summary>
    public IReadOnlyList<LogEvent> Signals { get; init; } = [];

    public bool IsCrash => Kind is RebootKind.BlueScreen or RebootKind.CriticalProcessFailure
        or RebootKind.PowerButtonForced or RebootKind.UnexpectedShutdown;

    /// <summary>Worth showing at sign-in even when the user only wants important restarts.</summary>
    public bool IsNotable => IsCrash || Kind == RebootKind.WindowsUpdate;

    public TimeSpan? PreviousSessionLength =>
        PreviousBootUtc is { } previous ? (ShutdownTimeUtc ?? BootTimeUtc) - previous : null;
}
