using System.Globalization;
using System.Text;
using AfterReboot.Core.Analysis;
using AfterReboot.Core.Dumps;
using AfterReboot.Core.Hardware;
using AfterReboot.Core.Localization;

namespace AfterReboot.Core.Reports;

/// <summary>Plain-text report for copying to the clipboard or saving to a file (e.g. to attach to a support request).</summary>
public static class ReportBuilder
{
    public static string Build(
        IReadOnlyList<BootRecord> history,
        IReadOnlyList<DumpFileInfo> dumps,
        CoreStatistics cores,
        CpuTopology topology,
        int detailedCount = 10)
    {
        var sb = new StringBuilder();
        sb.AppendLine(T.Get("App_Title"));
        sb.AppendLine(T.F("Report_Generated", T.Time(DateTime.UtcNow), Environment.MachineName, Environment.OSVersion.VersionString));
        sb.AppendLine(new string('=', 72));

        var stats = HistoryStatistics.From(history, DateTime.UtcNow);
        sb.AppendLine(T.F("Stats_Line", stats.Boots, stats.Crashes, stats.BlueScreens, stats.UnexpectedShutdowns, stats.Updates));
        foreach (var bugCheck in stats.TopBugChecks)
        {
            sb.AppendLine($"  {BugCheckCatalog.FormatCode(bugCheck.Code)} {bugCheck.Name} × {bugCheck.Count}");
        }

        AppendCores(sb, cores);
        sb.AppendLine();
        foreach (var record in history.Take(detailedCount))
        {
            AppendRecord(sb, record, CoreAnalyzer.Locate(record, dumps, topology));
            sb.AppendLine(new string('-', 72));
        }

        if (dumps.Count > 0)
        {
            sb.AppendLine(T.Get("Section_Dumps"));
            foreach (var dump in dumps)
            {
                var code = dump.BugCheckCode is { } c ? $"{BugCheckCatalog.FormatCode(c)} {dump.Descriptor?.Name}" : "";
                sb.AppendLine($"  {T.Time(dump.LastWriteUtc)}  {dump.Path}  {T.Size(dump.Size)}  {code}");
            }
        }

        sb.AppendLine();
        sb.AppendLine(T.Get("Report_AllBoots"));
        foreach (var record in history)
        {
            var extra = record.BugCheck is { } b ? " " + BootDescriber.BugCheckTitle(b) : "";
            sb.AppendLine($"  {T.ShortTime(record.BootTimeUtc)}  {BootDescriber.Title(record.Kind)}{extra}");
        }

        return sb.ToString();
    }

    private static void AppendCores(StringBuilder sb, CoreStatistics cores)
    {
        if (cores.Cores.Count == 0)
        {
            return;
        }

        sb.AppendLine();
        sb.AppendLine(T.Get("Section_Cores"));
        foreach (var core in cores.Cores)
        {
            sb.AppendLine($"  {BootDescriber.CoreText(core.Location)}: {T.F("Core_Counts", core.Crashes, core.HardwareErrors, T.ShortTime(core.LastUtc))}");
        }

        sb.AppendLine("  " + T.F("Core_Located", cores.LocatedCrashes, cores.BlueScreens));
        if (BootDescriber.SuspectCoreNote(cores) is { } note)
        {
            sb.AppendLine("  ! " + note);
        }
    }

    public static void AppendRecord(StringBuilder sb, BootRecord record, IReadOnlyList<CoreEvidence> cores)
    {
        sb.AppendLine($"{T.Time(record.BootTimeUtc)} — {BootDescriber.Title(record.Kind)}");
        sb.AppendLine(BootDescriber.Summary(record));
        Line(sb, "Field_BootType", BootDescriber.BootTypeText(record.BootType));
        if (record.PreviousBootUtc is { } previous)
        {
            Line(sb, "Field_PreviousBoot", T.Time(previous));
        }

        if (record.ShutdownTimeUtc is { } shutdown)
        {
            Line(sb, record.ShutdownTimeIsCrashTime ? "Field_CrashTime" : "Field_ShutdownTime", T.Time(shutdown));
        }

        if (record.PreviousSessionLength is { } length)
        {
            Line(sb, "Field_SessionLength", T.Duration(length));
        }

        if (record.Initiation is { } initiation)
        {
            Line(sb, "Field_Initiator", initiation.Process);
            Line(sb, "Field_User", initiation.User);
            Line(sb, "Field_Reason", $"{initiation.ReasonText} ({initiation.Reason})");
            Line(sb, "Field_Comment", initiation.Comment);
        }

        if (record.BugCheck is { } bugCheck)
        {
            Line(sb, "Field_StopCode", BootDescriber.BugCheckTitle(bugCheck));
            Line(sb, "Field_Parameters", string.Join(", ", bugCheck.Parameters.Select(p => "0x" + p.ToString("X16", CultureInfo.InvariantCulture))));
            Line(sb, "Field_Category", BootDescriber.CategoryText(bugCheck.Descriptor.Category));
            Line(sb, "Field_Dump", bugCheck.DumpPath);
        }

        foreach (var core in cores)
        {
            Line(sb, "CoreEvidence_" + core.Kind, BootDescriber.CoreEvidenceText(core));
        }

        foreach (var update in record.Updates)
        {
            sb.AppendLine($"  {(update.Succeeded ? "✔" : "✖")} {T.ShortTime(update.TimeUtc)} {update.Title}");
        }

        foreach (var signal in record.Signals.Take(10))
        {
            sb.AppendLine($"  ! {T.ShortTime(signal.TimeUtc)} {signal.Provider} {signal.Id}: {FirstLine(signal.Message)}");
        }

        foreach (var advice in BootDescriber.Advice(record))
        {
            sb.AppendLine("  • " + advice);
        }
    }

    private static void Line(StringBuilder sb, string key, string? value)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            sb.AppendLine($"  {T.Get(key)}: {value}");
        }
    }

    public static string FirstLine(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return "";
        }

        var line = text.Split('\n', 2)[0].Trim();
        return line.Length > 200 ? line[..200] + "…" : line;
    }
}
