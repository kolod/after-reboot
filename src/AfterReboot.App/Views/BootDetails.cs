using System.Globalization;
using AfterReboot.Core.Analysis;
using AfterReboot.Core.Events;
using AfterReboot.Core.Localization;
using AfterReboot.Core.Reports;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace AfterReboot.App.Views;

/// <summary>The detailed explanation of one boot, shared by the "Last restart" and "History" pages.</summary>
internal static class BootDetails
{
    public static StackPanel Build(BootRecord record, AppModel model)
    {
        var panel = new StackPanel { Spacing = 12 };

        var advice = BootDescriber.Advice(record);
        if (advice.Count > 0)
        {
            panel.Children.Add(Ui.Section(T.Get("Section_Advice"), "", Ui.Bullets(advice)));
        }

        panel.Children.Add(Ui.Section(T.Get("Section_Details"), "", Ui.KeyValues([.. Facts(record)])));

        if (record.BugCheck is { } bugCheck)
        {
            panel.Children.Add(BugCheckSection(record, bugCheck, model));
        }

        var cores = CoreAnalyzer.Locate(record, model.Dumps, model.Topology);
        if (cores.Count > 0)
        {
            var content = new List<UIElement>
            {
                Ui.KeyValues([.. cores.Select(c => (T.Get("CoreEvidence_" + c.Kind), (string?)BootDescriber.CoreEvidenceText(c)))]),
                Ui.Secondary(T.Get("Core_Explanation")),
            };
            if (model.Cores.Suspect is { } suspect && cores.Any(c => c.Location == suspect.Location))
            {
                content.Add(SuspectCore(model.Cores));
            }

            panel.Children.Add(Ui.Section(T.Get("Section_Core"), "\uE950", [.. content]));
        }

        if (record.Unclean is { } unclean)
        {
            panel.Children.Add(Ui.Section(T.Get("Section_KernelPower"), "",
                Ui.Secondary(T.Get("KernelPower_Explanation")),
                Ui.KeyValues(
                [
                    (T.Get("Field_PowerButton"), unclean.PowerButtonPressed ? T.Get("Yes") : T.Get("No")),
                    (T.Get("Field_LongPress"), unclean.LongPowerButtonPress ? T.Get("Yes") : T.Get("No")),
                    (T.Get("Field_SleepInProgress"), unclean.SleepInProgress != 0 ? T.F("Field_SleepState", unclean.SleepInProgress) : T.Get("No")),
                    (T.Get("Field_WheaBootErrors"), unclean.WheaBootErrorCount.ToString(CultureInfo.CurrentCulture)),
                ])));
        }

        if (record.Updates.Count > 0)
        {
            var list = new StackPanel { Spacing = 6 };
            foreach (var update in record.Updates)
            {
                var line = new Grid { ColumnSpacing = 10 };
                line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                line.Children.Add(Ui.Icon(update.Succeeded ? "" : "", 14,
                    Ui.KindBrush(update.Succeeded ? RebootKind.UserRestart : RebootKind.BlueScreen)));
                var time = Ui.Secondary(T.ShortTime(update.TimeUtc));
                Grid.SetColumn(time, 1);
                line.Children.Add(time);
                var title = Ui.Text(update.Succeeded || update.ErrorCode is null ? update.Title : $"{update.Title} ({update.ErrorCode})", selectable: true);
                Grid.SetColumn(title, 2);
                line.Children.Add(title);
                list.Children.Add(line);
            }

            panel.Children.Add(Ui.Section(T.Get("Section_Updates"), "", list));
        }

        if (record.Signals.Count > 0)
        {
            panel.Children.Add(Ui.Section(T.Get("Section_Signals"), "",
                Ui.Secondary(T.Get("Signals_Explanation")),
                EventList(record.Signals.Take(20))));
        }

        if (record.Kind != RebootKind.ResumeFromHibernation && record.PreviousBootUtc is not null)
        {
            panel.Children.Add(ProblemsSection(record, model));
        }

        return panel;
    }

    public static InfoBar SuspectCore(CoreStatistics cores) => new()
    {
        IsOpen = true,
        IsClosable = false,
        Severity = InfoBarSeverity.Warning,
        Message = BootDescriber.SuspectCoreNote(cores) ?? "",
    };

    private static IEnumerable<(string, string?)> Facts(BootRecord record)
    {
        yield return (T.Get("Field_BootTime"), T.Time(record.BootTimeUtc));
        yield return (T.Get("Field_BootType"), BootDescriber.BootTypeText(record.BootType));
        yield return (T.Get("Field_PreviousBoot"), record.PreviousBootUtc is { } p ? T.Time(p) : T.Get("Field_NotInLog"));
        if (record.ShutdownTimeUtc is { } shutdown)
        {
            yield return (T.Get(record.ShutdownTimeIsCrashTime ? "Field_CrashTime" : "Field_ShutdownTime"), T.Time(shutdown));
        }

        if (record.PreviousSessionLength is { } length)
        {
            yield return (T.Get("Field_SessionLength"), T.Duration(length));
        }

        yield return (T.Get("Field_CleanShutdown"), record.CleanShutdownLogged ? T.Get("Yes") : T.Get("No"));

        if (record.Initiation is { } initiation)
        {
            yield return (T.Get("Field_Initiator"), initiation.Process);
            yield return (T.Get("Field_InitiatedAt"), T.Time(initiation.TimeUtc));
            yield return (T.Get("Field_User"), initiation.User);
            yield return (T.Get("Field_Reason"), $"{initiation.ReasonText} ({initiation.Reason})");
            yield return (T.Get("Field_ShutdownType"), initiation.ShutdownTypeText);
            yield return (T.Get("Field_Comment"), initiation.Comment);
        }
    }

    private static Border BugCheckSection(BootRecord record, BugCheckInfo bugCheck, AppModel model)
    {
        var content = new List<UIElement>
        {
            Ui.Text(BootDescriber.BugCheckTitle(bugCheck), "SubtitleTextBlockStyle", selectable: true),
            Ui.Text(BootDescriber.CategoryText(bugCheck.Descriptor.Category)),
            Ui.KeyValues(
            [
                (T.Get("Field_Parameters"), string.Join("\n", bugCheck.Parameters.Select((value, i) =>
                    $"P{i + 1}: 0x{value.ToString("X16", CultureInfo.InvariantCulture)}"))),
                (T.Get("Field_Dump"), bugCheck.DumpPath),
                (T.Get("Field_ReportId"), bugCheck.ReportId),
            ]),
        };

        if (BootDescriber.RepeatNote(record, model.History) is { } repeat)
        {
            content.Add(new InfoBar { IsOpen = true, IsClosable = false, Severity = InfoBarSeverity.Warning, Message = repeat });
        }

        if (bugCheck.DumpPath is { } dump)
        {
            content.Add(DumpAnalysisPanel.Create(dump, model));
        }

        content.Add(Ui.Button(T.Get("Action_SearchCode"), "", (_, _) =>
            Ui.Launch("https://learn.microsoft.com/search/?terms="
                + Uri.EscapeDataString($"bug check {bugCheck.CodeText} {bugCheck.Descriptor.Name}".Trim()))));

        return Ui.Section(T.Get("Section_BugCheck"), "", [.. content]);
    }

    private static Border ProblemsSection(BootRecord record, AppModel model)
    {
        var host = new StackPanel { Spacing = 8 };
        var end = record.ShutdownTimeUtc ?? record.BootTimeUtc;
        var start = record.PreviousBootUtc ?? end.AddDays(-1);
        Button? load = null;
        load = Ui.Button(T.Get("Action_LoadProblems"), "", async (_, _) =>
        {
            load!.IsEnabled = false;
            host.Children.Clear();
            host.Children.Add(new ProgressRing { IsActive = true, HorizontalAlignment = HorizontalAlignment.Left });
            var events = await Task.Run(() => model.Events.ReadProblems(start, end, 40, CancellationToken.None));
            host.Children.Clear();
            host.Children.Add(events.Count == 0 ? Ui.Secondary(T.Get("Problems_None")) : EventList(events));
            load.IsEnabled = true;
        });

        return Ui.Section(T.Get("Section_Problems"), "",
            Ui.Secondary(T.Get("Problems_Explanation")), load, host);
    }

    public static StackPanel EventList(IEnumerable<LogEvent> events)
    {
        var list = new StackPanel { Spacing = 4 };
        foreach (var e in events)
        {
            var header = $"{T.Time(e.TimeUtc)}  ·  {T.Level(e.Level)}  ·  {e.Provider} ({e.Id})";
            var summary = ReportBuilder.FirstLine(e.Message);
            var headerPanel = new StackPanel { Spacing = 2 };
            headerPanel.Children.Add(new TextBlock { Text = header, TextWrapping = TextWrapping.Wrap });
            if (summary.Length > 0)
            {
                headerPanel.Children.Add(Ui.Secondary(summary));
            }

            list.Children.Add(new Expander
            {
                Header = headerPanel,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Content = Ui.Text(e.Message ?? string.Join("\n", e.Data.Select(kv => $"{kv.Key} = {kv.Value}")), selectable: true),
            });
        }

        return list;
    }
}
