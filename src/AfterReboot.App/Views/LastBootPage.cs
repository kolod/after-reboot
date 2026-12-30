using System.Globalization;
using AfterReboot.Core.Analysis;
using AfterReboot.Core.Localization;
using AfterReboot.Core.Reports;
using AfterReboot.Core.Startup;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.ApplicationModel.DataTransfer;

namespace AfterReboot.App.Views;

/// <summary>What the user sees after signing in: why the computer restarted this time.</summary>
public sealed partial class LastBootPage(AppModel model, MainWindow window) : AppPage(model, window)
{
    public override void Refresh()
    {
        Body.Children.Clear();
        Body.Children.Add(Toolbar(Model, Body));

        if (Model.LoadError is { } error)
        {
            Body.Children.Add(Info(T.Get("Load_ErrorTitle"), error, InfoBarSeverity.Error));
        }

        if (Model.Autostart != AutostartState.Registered && !Model.IsLoading && Model.History.Count > 0)
        {
            var enable = new Button { Content = T.Get("Action_EnableAutostart") };
            enable.Click += (_, _) => Window.Navigate("settings");
            Body.Children.Add(Info(T.Get("Autostart_OffTitle"),
                T.Get(Model.Autostart == AutostartState.RegisteredForOtherPath ? "Autostart_OtherPath" : "Autostart_OffMessage"),
                InfoBarSeverity.Informational, enable));
        }

        var latest = Model.History.FirstOrDefault();
        if (latest is null)
        {
            Body.Children.Add(Model.IsLoading || !Model.HasLoaded
                ? LoadingIndicator()
                : Ui.Card(Ui.Text(T.Get("History_Empty"))));
            return;
        }

        Body.Children.Add(Hero(latest, Model.History));

        var recentCrashes = Model.History.Skip(1).Where(r => r.IsCrash).Take(3).ToList();
        Body.Children.Add(BootDetails.Build(latest, Model));
        if (recentCrashes.Count > 0)
        {
            Body.Children.Add(RecentCrashes(recentCrashes));
        }
    }

    private static UIElement LoadingIndicator()
    {
        var row = Ui.Row(new ProgressRing { IsActive = true, Width = 24, Height = 24 }, Ui.Text(T.Get("Load_Reading")));
        row.Padding = new Thickness(0, 24, 0, 0);
        return row;
    }

    private static Border Hero(BootRecord record, IReadOnlyList<BootRecord> history)
    {
        var grid = new Grid { ColumnSpacing = 20 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.Children.Add(Ui.KindBadge(record.Kind, 64));

        var text = new StackPanel { Spacing = 6 };
        text.Children.Add(Ui.Secondary(T.Get("Hero_Caption")));
        text.Children.Add(Ui.Text(BootDescriber.Title(record.Kind), "TitleTextBlockStyle"));
        text.Children.Add(Ui.Text(BootDescriber.Summary(record), selectable: true));
        var uptime = DateTime.UtcNow - record.BootTimeUtc;
        text.Children.Add(Ui.Secondary(T.F("Hero_BootedAt", T.Time(record.BootTimeUtc), T.Duration(uptime))));

        var stats = HistoryStatistics.From(history, DateTime.UtcNow);
        if (stats.Crashes > 0)
        {
            text.Children.Add(Ui.Secondary(T.F("Hero_CrashStats", stats.CrashesLast7Days, stats.Crashes,
                stats.FirstBootUtc is { } first ? T.ShortTime(first) : "")));
        }

        Grid.SetColumn(text, 1);
        grid.Children.Add(text);
        return Ui.Card(grid, 24);
    }

    private static Border RecentCrashes(List<BootRecord> crashes)
    {
        var list = new StackPanel { Spacing = 8 };
        foreach (var crash in crashes)
        {
            var row = new Grid { ColumnSpacing = 12 };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.Children.Add(Ui.KindBadge(crash.Kind, 28));
            var text = new StackPanel();
            var title = BootDescriber.Title(crash.Kind) + (crash.BugCheck is { } b ? " — " + BootDescriber.BugCheckTitle(b) : "");
            text.Children.Add(Ui.Text(title, "BodyStrongTextBlockStyle"));
            text.Children.Add(Ui.Secondary(T.Time(crash.ShutdownTimeUtc ?? crash.BootTimeUtc)));
            Grid.SetColumn(text, 1);
            row.Children.Add(text);
            list.Children.Add(row);
        }

        return Ui.Section(T.Get("Section_RecentCrashes"), "", list);
    }

    /// <summary>Refresh / copy report / save report, shared with the history page.</summary>
    internal static UIElement Toolbar(AppModel model, StackPanel messageHost)
    {
        var refresh = Ui.Button(T.Get("Action_Refresh"), "", async (_, _) => await model.LoadAsync());
        var copy = Ui.Button(T.Get("Action_CopyReport"), "", (_, _) =>
        {
            var package = new DataPackage();
            package.SetText(ReportBuilder.Build(model.History, model.Dumps, model.Cores, model.Topology));
            Clipboard.SetContent(package);
            ShowMessage(messageHost, Info(T.Get("Report_Copied"), "", InfoBarSeverity.Success));
        });
        var save = Ui.Button(T.Get("Action_SaveReport"), "", (_, _) =>
        {
            try
            {
                var folder = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
                var path = Path.Combine(folder, $"AfterReboot-{DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture)}.txt");
                File.WriteAllText(path, ReportBuilder.Build(model.History, model.Dumps, model.Cores, model.Topology, detailedCount: 50), System.Text.Encoding.UTF8);
                var open = new Button { Content = T.Get("Action_ShowInExplorer") };
                open.Click += (_, _) => Ui.ShowInExplorer(path);
                ShowMessage(messageHost, Info(T.Get("Report_Saved"), path, InfoBarSeverity.Success, open));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                ShowMessage(messageHost, Info(T.Get("Report_SaveFailed"), ex.Message, InfoBarSeverity.Error));
            }
        });
        var events = Ui.Button(T.Get("Action_EventViewer"), "", (_, _) => Ui.Launch("eventvwr.msc"));
        var reliability = Ui.Button(T.Get("Action_Reliability"), "", (_, _) => Ui.Launch("perfmon.exe", "/rel"));

        refresh.IsEnabled = !model.IsLoading;
        var bar = Ui.Row(refresh, copy, save, events, reliability);
        return new ScrollViewer
        {
            Content = bar,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            HorizontalScrollMode = ScrollMode.Auto,
            VerticalScrollMode = ScrollMode.Disabled,
        };
    }

    private static void ShowMessage(StackPanel host, InfoBar message)
    {
        foreach (var old in host.Children.OfType<InfoBar>().Where(i => i.Tag as string == "toolbar-message").ToList())
        {
            host.Children.Remove(old);
        }

        message.Tag = "toolbar-message";
        host.Children.Insert(Math.Min(1, host.Children.Count), message);
    }
}
