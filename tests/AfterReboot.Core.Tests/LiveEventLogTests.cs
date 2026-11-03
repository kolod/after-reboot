using AfterReboot.Core.Analysis;
using AfterReboot.Core.Dumps;
using AfterReboot.Core.Events;
using AfterReboot.Core.Localization;
using AfterReboot.Core.Reports;

namespace AfterReboot.Core.Tests;

/// <summary>Reads this machine's event log. Opt-in: set AFTERREBOOT_INTEGRATION=1.</summary>
public sealed class LiveEventLogTests
{
    [Fact]
    public void Reads_and_analyzes_the_local_event_log()
    {
        Assert.SkipUnless(Environment.GetEnvironmentVariable("AFTERREBOOT_INTEGRATION") == "1", "Set AFTERREBOOT_INTEGRATION=1.");

        var events = new EventLogSource().ReadRebootEvents(DateTime.UtcNow.AddDays(-60), TestContext.Current.CancellationToken);
        var history = RebootAnalyzer.Analyze(events);

        Assert.NotEmpty(history);
        Assert.True(history[0].BootTimeUtc <= DateTime.UtcNow);

        T.SetLanguage(Environment.GetEnvironmentVariable("AFTERREBOOT_LANG") ?? "en");
        var report = ReportBuilder.Build(history, DumpScanner.Scan(), detailedCount: 12);
        if (Environment.GetEnvironmentVariable("AFTERREBOOT_REPORT") is { Length: > 0 } path)
        {
            File.WriteAllText(path, report);
        }
    }
}
