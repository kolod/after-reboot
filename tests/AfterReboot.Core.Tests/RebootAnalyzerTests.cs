using AfterReboot.Core.Analysis;
using AfterReboot.Core.Events;
using static AfterReboot.Core.Tests.EventFactory;

namespace AfterReboot.Core.Tests;

public sealed class RebootAnalyzerTests
{
    private static readonly DateTime Start = Day.AddHours(1);
    private static readonly DateTime Boot2 = Day.AddHours(6).AddMinutes(26);

    private static BootRecord Latest(params LogEvent[] events) => RebootAnalyzer.Analyze(events)[0];

    [Fact]
    public void Update_restart_is_recognized_by_reason_code()
    {
        var record = Latest(
            Boot(Start),
            Initiation(Boot2.AddMinutes(-2), @"C:\WINDOWS\uus\AMD64\MoNotificationUx.exe", "0x80020010", "перезапустити"),
            OsShutdown(Boot2.AddMinutes(-1)),
            Boot(Boot2));

        Assert.Equal(RebootKind.WindowsUpdate, record.Kind);
        Assert.True(record.IsNotable);
        Assert.False(record.IsCrash);
        Assert.Equal("MoNotificationUx.exe", record.Initiation!.ProcessFileName);
    }

    [Fact]
    public void Update_restart_is_recognized_by_process_even_with_generic_reason()
    {
        var record = Latest(
            Boot(Start),
            Initiation(Boot2.AddMinutes(-2), @"C:\WINDOWS\servicing\TrustedInstaller.exe", "0x80000000"),
            OsShutdown(Boot2.AddMinutes(-1)),
            Boot(Boot2));

        Assert.Equal(RebootKind.WindowsUpdate, record.Kind);
    }

    [Fact]
    public void Explorer_restart_is_a_user_restart()
    {
        var record = Latest(
            Boot(Start),
            Initiation(Boot2.AddMinutes(-1), "Explorer.EXE", "0x20004", "перезапустити"),
            OsShutdown(Boot2.AddSeconds(-30)),
            Boot(Boot2));

        Assert.Equal(RebootKind.UserRestart, record.Kind);
        Assert.True(record.CleanShutdownLogged);
        Assert.Equal(Boot2.AddSeconds(-30), record.ShutdownTimeUtc);
    }

    [Fact]
    public void Shutdown_followed_by_a_later_power_on()
    {
        var record = Latest(
            Boot(Start),
            Initiation(Start.AddHours(2), "Explorer.EXE", "0x20004", "вимкнути"),
            OsShutdown(Start.AddHours(2).AddSeconds(20)),
            Boot(Boot2));

        Assert.Equal(RebootKind.ShutdownAndPowerOn, record.Kind);
    }

    [Fact]
    public void Blue_screen_takes_code_and_dump_from_the_wer_report()
    {
        var record = Latest(
            Boot(Start),
            Boot(Boot2),
            KernelPower41(Boot2.AddSeconds(2), bugcheck: 80),
            Unexpected6008(Boot2.AddSeconds(11)),
            WerBugCheck(Boot2.AddSeconds(30)));

        Assert.Equal(RebootKind.BlueScreen, record.Kind);
        Assert.True(record.IsCrash);
        Assert.Equal(0x50u, record.BugCheck!.Code);
        Assert.Equal("PAGE_FAULT_IN_NONPAGED_AREA", record.BugCheck.Descriptor.Name);
        Assert.Equal(BugCheckCategory.Memory, record.BugCheck.Descriptor.Category);
        Assert.Equal(@"C:\WINDOWS\Minidump\110126-11796-01.dmp", record.BugCheck.DumpPath);
        Assert.Equal([0xffffd916b92e302dUL, 0UL, 0xfffff807d3f791f9UL, 2UL], record.BugCheck.Parameters);
    }

    [Fact]
    public void Blue_screen_without_wer_report_uses_kernel_power_41_decimal_code()
    {
        var record = Latest(Boot(Start), Boot(Boot2), KernelPower41(Boot2.AddSeconds(2), bugcheck: 131073));

        Assert.Equal(RebootKind.BlueScreen, record.Kind);
        Assert.Equal(0x20001u, record.BugCheck!.Code);
        Assert.Equal("HYPERVISOR_ERROR", record.BugCheck.Descriptor.Name);
        Assert.Null(record.BugCheck.DumpPath);
    }

    [Fact]
    public void Unclean_shutdown_without_bugcheck_is_unexpected_and_has_crash_time()
    {
        var record = Latest(
            Boot(Start),
            Boot(Boot2),
            KernelPower41(Boot2.AddSeconds(2)),
            Unexpected6008(Boot2.AddSeconds(11)));

        Assert.Equal(RebootKind.UnexpectedShutdown, record.Kind);
        Assert.True(record.ShutdownTimeIsCrashTime);
        Assert.Equal(new DateTime(2026, 11, 3, 4, 20, 25, 184, DateTimeKind.Utc), record.ShutdownTimeUtc);
        Assert.False(record.HungDuringShutdown);
    }

    [Fact]
    public void Power_button_hold_is_recognized()
    {
        var record = Latest(Boot(Start), Boot(Boot2), KernelPower41(Boot2.AddSeconds(2), powerButton: "133456789012345678"));

        Assert.Equal(RebootKind.PowerButtonForced, record.Kind);
    }

    [Fact]
    public void Hang_while_restarting_for_an_update_is_flagged()
    {
        var record = Latest(
            Boot(Start),
            Initiation(Boot2.AddMinutes(-20), @"C:\WINDOWS\servicing\TrustedInstaller.exe", "0x80020003"),
            Boot(Boot2),
            KernelPower41(Boot2.AddSeconds(2)));

        Assert.Equal(RebootKind.UnexpectedShutdown, record.Kind);
        Assert.True(record.HungDuringShutdown);
        Assert.True(record.UpdateInitiated);
    }

    [Fact]
    public void Wininit_restart_after_lsass_failure_is_a_critical_process_failure()
    {
        var record = Latest(
            Boot(Start),
            Initiation(Boot2.AddMinutes(-1), "wininit.exe", "0x50006", "restart",
                comment: "The system process 'C:\\WINDOWS\\system32\\lsass.exe' terminated unexpectedly with status code -1073740791.", user: ""),
            Boot(Boot2));

        Assert.Equal(RebootKind.CriticalProcessFailure, record.Kind);
        Assert.True(record.IsCrash);
    }

    [Fact]
    public void Crash_reports_of_one_boot_do_not_leak_into_the_next_boot()
    {
        var boot3 = Boot2.AddHours(5);
        var records = RebootAnalyzer.Analyze(
        [
            Boot(Start),
            Boot(Boot2),
            KernelPower41(Boot2.AddSeconds(2)),
            Unexpected6008(Boot2.AddSeconds(11)),
            Initiation(boot3.AddMinutes(-1), "Explorer.EXE", "0x20004"),
            OsShutdown(boot3.AddSeconds(-20)),
            Boot(boot3),
        ]);

        Assert.Equal(3, records.Count);
        Assert.Equal(boot3, records[0].BootTimeUtc);
        Assert.Equal(RebootKind.UserRestart, records[0].Kind);
        Assert.Equal(RebootKind.UnexpectedShutdown, records[1].Kind);
        Assert.Equal(RebootKind.Unknown, records[2].Kind);
        Assert.Equal(Boot2, records[0].PreviousBootUtc);
    }

    [Fact]
    public void Kernel_boot_27_merges_with_kernel_general_12_and_marks_fast_startup()
    {
        var records = RebootAnalyzer.Analyze(
        [
            Boot(Start),
            BootKind(Start, 0),
            Initiation(Start.AddHours(1), "Explorer.EXE", "0x20004", "power off"),
            OsShutdown(Start.AddHours(1).AddSeconds(10)),
            BootKind(Boot2, 1),
        ]);

        Assert.Equal(2, records.Count);
        Assert.Equal(BootType.FastStartup, records[0].BootType);
        Assert.Equal(RebootKind.ShutdownAndPowerOn, records[0].Kind);
        Assert.Equal(BootType.Cold, records[1].BootType);
    }

    [Fact]
    public void Resume_from_hibernation_is_not_a_restart()
    {
        var record = Latest(Boot(Start), BootKind(Boot2, 2));

        Assert.Equal(RebootKind.ResumeFromHibernation, record.Kind);
        Assert.False(record.IsNotable);
    }

    [Fact]
    public void Updates_installed_before_the_restart_are_listed_once()
    {
        var record = Latest(
            Boot(Start),
            UpdateInstalled(Boot2.AddHours(-3), "2026-11 Cumulative Update (KB5099999)"),
            UpdateInstalled(Boot2.AddHours(-2), "2026-11 Cumulative Update (KB5099999)"),
            UpdateInstalled(Boot2.AddHours(-1), "Defender update"),
            Initiation(Boot2.AddMinutes(-2), "MoUsoCoreWorker.exe", "0x80020010"),
            Boot(Boot2),
            UpdateInstalled(Boot2.AddMinutes(3), "Servicing stack update"));

        Assert.Equal(RebootKind.WindowsUpdate, record.Kind);
        Assert.Equal(["Servicing stack update", "Defender update", "2026-11 Cumulative Update (KB5099999)"],
            record.Updates.Select(u => u.Title));
    }

    [Fact]
    public void Hardware_signals_of_the_previous_session_are_attached()
    {
        var whea = Ev(Providers.Whea, 18, Boot2.AddMinutes(-5)) with { Level = 2, Message = "A fatal hardware error has occurred." };
        var healthy = Ev(Providers.Ntfs, 98, Start.AddSeconds(30)) with { Level = 4, Message = "Volume C: is healthy." };
        var dumpFailed = Ev(Providers.VolMgr, 161, Boot2.AddSeconds(20)) with { Level = 2 };
        var record = Latest(Boot(Start), healthy, whea, Boot(Boot2), KernelPower41(Boot2.AddSeconds(2)), dumpFailed);

        Assert.Equal([dumpFailed, whea], record.Signals);
        Assert.Contains(AfterReboot.Core.Reports.BootDescriber.Advice(record), a => a.Contains("WHEA", StringComparison.Ordinal));
    }

    [Fact]
    public void Winlogon_carrying_out_a_user_request_is_not_the_initiator()
    {
        var record = Latest(
            Boot(Start),
            Initiation(Boot2.AddSeconds(-37), "Explorer.EXE", "0x20004", "перезапустити"),
            Initiation(Boot2.AddSeconds(-32), @"C:\WINDOWS\system32\winlogon.exe", "0x500ff", "перезапустити", user: @"NT AUTHORITY\SYSTEM"),
            OsShutdown(Boot2.AddSeconds(-10)),
            Boot(Boot2));

        Assert.Equal(RebootKind.UserRestart, record.Kind);
        Assert.Equal("Explorer.EXE", record.Initiation!.ProcessFileName);
    }

    [Fact]
    public void Old_restart_request_before_a_crash_is_not_a_hang()
    {
        var record = Latest(
            Boot(Start),
            Initiation(Start.AddMinutes(10), "Explorer.EXE", "0x20004"),
            Boot(Boot2),
            KernelPower41(Boot2.AddSeconds(2)),
            Unexpected6008(Boot2.AddSeconds(11)));

        Assert.Equal(RebootKind.UnexpectedShutdown, record.Kind);
        Assert.False(record.HungDuringShutdown);
    }

    [Theory]
    [InlineData("Security Intelligence Update for Microsoft Defender Antivirus - KB2267602 (Version 1.463.107.0)", true)]
    [InlineData("9NRZT3Q9R3DL-Microsoft.WindowsAppRuntime.2", true)]
    [InlineData("2026-11 Cumulative Update for Windows 11 Version 25H2 for x64-based Systems (KB5099999)", false)]
    [InlineData("NVIDIA - Display - 32.0.15.8180", false)]
    public void Routine_updates_are_hidden(string title, bool routine) =>
        Assert.Equal(routine, RebootAnalyzer.IsRoutineUpdate(title));

    [Fact]
    public void Records_are_newest_first()
    {
        var records = RebootAnalyzer.Analyze([Boot(Boot2), Boot(Start), Boot(Boot2.AddDays(1))]);

        Assert.Equal([Boot2.AddDays(1), Boot2, Start], records.Select(r => r.BootTimeUtc));
    }

    [Fact]
    public void Empty_history_yields_no_records() => Assert.Empty(RebootAnalyzer.Analyze([]));
}
