using System.Globalization;
using AfterReboot.Core.Analysis;
using AfterReboot.Core.Localization;
using AfterReboot.Core.Reports;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace AfterReboot.App.Views;

/// <summary>All boots in the event log period with statistics and the details of the selected one.</summary>
public sealed partial class HistoryPage : AppPage
{
    private readonly StackPanel _top = new() { Spacing = 12 };
    private readonly ListView _list = new() { SelectionMode = ListViewSelectionMode.Single };
    private readonly ContentControl _details = new()
    {
        HorizontalContentAlignment = HorizontalAlignment.Stretch,
        VerticalContentAlignment = VerticalAlignment.Top,
    };

    private readonly ComboBox _filter = new() { MinWidth = 220 };
    private List<BootRecord> _shown = [];

    public HistoryPage(AppModel model, MainWindow window)
        : base(model, window, scroll: false)
    {
        _filter.Items.Add(T.Get("Filter_All"));
        _filter.Items.Add(T.Get("Filter_Crashes"));
        _filter.Items.Add(T.Get("Filter_Updates"));
        _filter.SelectedIndex = 0;
        _filter.SelectionChanged += (_, _) => FillList();
        _list.SelectionChanged += (_, _) => ShowSelected();

        var root = new Grid { Padding = new Thickness(24, 16, 24, 16), RowSpacing = 12, ColumnSpacing = 16 };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(380) });
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        Grid.SetColumnSpan(_top, 2);
        root.Children.Add(_top);

        var left = new Grid { RowSpacing = 8 };
        left.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        left.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        left.Children.Add(_filter);
        Grid.SetRow(_list, 1);
        left.Children.Add(_list);
        var leftCard = Ui.Card(left, 8);
        Grid.SetRow(leftCard, 1);
        root.Children.Add(leftCard);

        var right = new ScrollViewer { Content = _details, HorizontalScrollMode = ScrollMode.Disabled, Padding = new Thickness(0, 0, 12, 0) };
        Grid.SetRow(right, 1);
        Grid.SetColumn(right, 1);
        root.Children.Add(right);
        Content = root;
    }

    public override void Refresh()
    {
        _top.Children.Clear();
        _top.Children.Add(LastBootPage.Toolbar(Model, _top));
        _top.Children.Add(StatsRow(HistoryStatistics.From(Model.History, DateTime.UtcNow)));
        if (Model.Cores.Cores.Count > 0)
        {
            _top.Children.Add(CoresExpander());
        }

        FillList();
    }

    private UIElement StatsRow(HistoryStatistics stats)
    {
        var row = new Grid { ColumnSpacing = 12 };
        var tiles = new (string Label, int Value, RebootKind Kind)[]
        {
            (T.Get("Stats_Boots"), stats.Boots, RebootKind.UserRestart),
            (T.Get("Stats_Crashes"), stats.Crashes, RebootKind.UnexpectedShutdown),
            (T.Get("Stats_BlueScreens"), stats.BlueScreens, RebootKind.BlueScreen),
            (T.Get("Stats_Unexpected"), stats.UnexpectedShutdowns, RebootKind.PowerButtonForced),
            (T.Get("Stats_Updates"), stats.Updates, RebootKind.WindowsUpdate),
        };
        for (var i = 0; i < tiles.Length; i++)
        {
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var (label, value, kind) = tiles[i];
            var tile = new StackPanel { Spacing = 4 };
            tile.Children.Add(Ui.Row(Ui.Icon(Ui.KindGlyph(kind), 14, Ui.KindBrush(kind)), Ui.Secondary(label)));
            tile.Children.Add(Ui.Text(value.ToString(CultureInfo.CurrentCulture), "SubtitleTextBlockStyle"));
            var card = Ui.Card(tile, 12);
            Grid.SetColumn(card, i);
            row.Children.Add(card);
        }

        var panel = new StackPanel { Spacing = 8 };
        panel.Children.Add(row);
        var period = stats.FirstBootUtc is { } first ? T.F("Stats_Period", T.ShortTime(first), Model.Settings.HistoryDays) : "";
        var codes = string.Join("   ", stats.TopBugChecks.Take(5).Select(c =>
            $"{AfterReboot.Core.Analysis.BugCheckCatalog.FormatCode(c.Code)} {c.Name} × {c.Count}"));
        panel.Children.Add(Ui.Secondary(codes.Length > 0 ? $"{period}   {T.Get("Stats_TopCodes")}: {codes}" : period));
        return panel;
    }

    /// <summary>Crashes and hardware errors per physical core; collapsed because the page itself does not scroll.</summary>
    private Expander CoresExpander()
    {
        var cores = Model.Cores;
        var table = new Grid { ColumnSpacing = 24, RowSpacing = 6 };
        for (var i = 0; i < 5; i++)
        {
            table.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        }

        void AddRow(Func<string, TextBlock> create, params string[] cells)
        {
            var row = table.RowDefinitions.Count;
            table.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            for (var i = 0; i < cells.Length; i++)
            {
                var cell = create(cells[i]);
                Grid.SetRow(cell, row);
                Grid.SetColumn(cell, i);
                table.Children.Add(cell);
            }
        }

        AddRow(Ui.Secondary, T.Get("Core_ColCore"), T.Get("Core_ColProcessors"), T.Get("Stats_BlueScreens"), T.Get("Core_ColErrors"), T.Get("Core_ColLast"));
        foreach (var core in cores.Cores)
        {
            AddRow(text => Ui.Text(text),
                BootDescriber.CoreName(core.Location),
                core.Location.Core is { } c ? string.Join(", ", c.LogicalProcessors) : "—",
                core.Crashes.ToString(CultureInfo.CurrentCulture),
                core.HardwareErrors.ToString(CultureInfo.CurrentCulture),
                T.ShortTime(core.LastUtc));
        }

        var content = new StackPanel { Spacing = 10 };
        if (cores.Suspect is not null)
        {
            content.Children.Add(BootDetails.SuspectCore(cores));
        }

        content.Children.Add(table);
        var located = T.F("Core_Located", cores.LocatedCrashes, cores.BlueScreens);
        content.Children.Add(Ui.Secondary(Model.DumpsAccessDenied ? $"{located} {T.Get("Core_NeedAdmin")}" : located));
        content.Children.Add(Ui.Secondary(T.Get("Core_Explanation")));

        var top = cores.Suspect ?? cores.Cores[0];
        return new Expander
        {
            Header = $"{T.Get("Section_Cores")} · {BootDescriber.CoreName(top.Location)}: {T.F("Core_Counts", top.Crashes, top.HardwareErrors, T.ShortTime(top.LastUtc))}",
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Content = new ScrollViewer { Content = content, MaxHeight = 260, HorizontalScrollMode = ScrollMode.Disabled },
        };
    }

    private void FillList()
    {
        var selectedBoot = (_list.SelectedIndex >= 0 && _list.SelectedIndex < _shown.Count) ? _shown[_list.SelectedIndex].BootTimeUtc : (DateTime?)null;
        _shown = _filter.SelectedIndex switch
        {
            1 => [.. Model.History.Where(r => r.IsCrash)],
            2 => [.. Model.History.Where(r => r.Kind == RebootKind.WindowsUpdate)],
            _ => [.. Model.History],
        };

        _list.Items.Clear();
        foreach (var record in _shown)
        {
            var row = new Grid { ColumnSpacing = 12, Padding = new Thickness(0, 6, 0, 6) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.Children.Add(Ui.KindBadge(record.Kind, 28));
            var text = new StackPanel();
            text.Children.Add(new TextBlock { Text = BootDescriber.Title(record.Kind), TextTrimming = TextTrimming.CharacterEllipsis });
            var detail = record.BugCheck is { } b ? BootDescriber.BugCheckTitle(b)
                : record.Initiation?.ProcessFileName ?? BootDescriber.BootTypeText(record.BootType);
            text.Children.Add(Ui.Secondary($"{T.ShortTime(record.BootTimeUtc)} · {detail}"));
            Grid.SetColumn(text, 1);
            row.Children.Add(text);
            _list.Items.Add(row);
        }

        var index = selectedBoot is { } boot ? _shown.FindIndex(r => r.BootTimeUtc == boot) : -1;
        _list.SelectedIndex = index >= 0 ? index : (_shown.Count > 0 ? 0 : -1);
        ShowSelected();
    }

    private void ShowSelected()
    {
        if (_list.SelectedIndex < 0 || _list.SelectedIndex >= _shown.Count)
        {
            _details.Content = Ui.Card(Ui.Text(Model.HasLoaded ? T.Get("History_Empty") : T.Get("Load_Reading")));
            return;
        }

        var record = _shown[_list.SelectedIndex];
        var panel = new StackPanel { Spacing = 12 };
        var header = new Grid { ColumnSpacing = 16 };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.Children.Add(Ui.KindBadge(record.Kind, 44));
        var text = new StackPanel { Spacing = 4 };
        text.Children.Add(Ui.Text(BootDescriber.Title(record.Kind), "SubtitleTextBlockStyle"));
        text.Children.Add(Ui.Text(BootDescriber.Summary(record), selectable: true));
        Grid.SetColumn(text, 1);
        header.Children.Add(text);
        panel.Children.Add(Ui.Card(header));
        panel.Children.Add(BootDetails.Build(record, Model));
        _details.Content = panel;
    }
}
