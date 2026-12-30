namespace AfterReboot.Core.Events;

/// <summary>Event providers and IDs that describe how a Windows session ended and the next one started.</summary>
public static class Providers
{
    public const string KernelGeneral = "Microsoft-Windows-Kernel-General";   // 12 OS started, 13 OS shutting down
    public const string KernelBoot = "Microsoft-Windows-Kernel-Boot";         // 27 boot type
    public const string KernelPower = "Microsoft-Windows-Kernel-Power";       // 41 rebooted without clean shutdown, 109 shutdown transition
    public const string EventLog = "EventLog";                                // 6005 started, 6006 stopped, 6008 unexpected shutdown
    public const string User32 = "User32";                                    // 1074 shutdown initiated by a process
    public const string WerSystem = "Microsoft-Windows-WER-SystemErrorReporting"; // 1001 rebooted from a bugcheck
    public const string BugCheckLegacy = "BugCheck";                          // 1001 on older systems
    public const string WindowsUpdate = "Microsoft-Windows-WindowsUpdateClient"; // 19 installed, 20 failed
    public const string Whea = "Microsoft-Windows-WHEA-Logger";
    public const string Display = "Display";                                  // 4101 display driver stopped responding
    public const string Disk = "disk";
    public const string VolMgr = "volmgr";                                    // 46/161 crash dump could not be written
    public const string Ntfs = "Microsoft-Windows-Ntfs";

    public const int OsStarted = 12;
    public const int OsShutdown = 13;
    public const int BootType = 27;
    public const int UncleanReboot = 41;
    public const int ShutdownTransition = 109;
    public const int EventLogStarted = 6005;
    public const int EventLogStopped = 6006;
    public const int UnexpectedShutdown = 6008;
    public const int ShutdownInitiated = 1074;
    public const int BugCheckReport = 1001;
    public const int UpdateInstalled = 19;
    public const int UpdateFailed = 20;
    public const int WheaFatal = 18;

    /// <summary>Hardware and driver warnings worth showing next to a failure.</summary>
    public static readonly IReadOnlyList<string> SignalProviders = [Whea, Display, Disk, VolMgr, Ntfs];

    public static bool IsSignal(LogEvent e) => SignalProviders.Any(e.IsFrom);
}
