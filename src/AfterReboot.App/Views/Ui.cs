using System.Diagnostics;
using AfterReboot.Core.Analysis;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace AfterReboot.App.Views;

/// <summary>Small builders for the card-based layout used by all pages.</summary>
internal static class Ui
{
    public static T Res<T>(string key) where T : class =>
        Application.Current.Resources.TryGetValue(key, out var value) && value is T typed
            ? typed
            : throw new KeyNotFoundException(key);

    public static Border Card(UIElement content, double padding = 16) => new()
    {
        Background = Res<Brush>("CardBackgroundFillColorDefaultBrush"),
        BorderBrush = Res<Brush>("CardStrokeColorDefaultBrush"),
        BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(8),
        Padding = new Thickness(padding),
        Child = content,
    };

    public static Border Section(string title, string glyph, params UIElement[] content)
    {
        var panel = new StackPanel { Spacing = 10 };
        var header = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
        header.Children.Add(Icon(glyph, 16));
        header.Children.Add(new TextBlock { Text = title, Style = Res<Style>("BodyStrongTextBlockStyle") });
        panel.Children.Add(header);
        foreach (var element in content)
        {
            panel.Children.Add(element);
        }

        return Card(panel);
    }

    public static TextBlock Text(string text, string style = "BodyTextBlockStyle", bool selectable = false) => new()
    {
        Text = text,
        Style = Res<Style>(style),
        TextWrapping = TextWrapping.Wrap,
        IsTextSelectionEnabled = selectable,
    };

    public static TextBlock Secondary(string text) => new()
    {
        Text = text,
        Style = Res<Style>("CaptionTextBlockStyle"),
        Foreground = Res<Brush>("TextFillColorSecondaryBrush"),
        TextWrapping = TextWrapping.Wrap,
    };

    public static FontIcon Icon(string glyph, double size, Brush? foreground = null)
    {
        var icon = new FontIcon { Glyph = glyph, FontSize = size };
        if (foreground is not null)
        {
            icon.Foreground = foreground;
        }

        return icon;
    }

    /// <summary>Two-column "label: value" grid; rows with an empty value are skipped.</summary>
    public static Grid KeyValues(IEnumerable<(string Key, string? Value)> rows)
    {
        var grid = new Grid { ColumnSpacing = 16, RowSpacing = 6 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var row = 0;
        foreach (var (key, value) in rows)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                continue;
            }

            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var label = new TextBlock
            {
                Text = key,
                Foreground = Res<Brush>("TextFillColorSecondaryBrush"),
                TextWrapping = TextWrapping.Wrap,
                MaxWidth = 260,
            };
            var text = new TextBlock { Text = value, TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true };
            Grid.SetRow(label, row);
            Grid.SetRow(text, row);
            Grid.SetColumn(text, 1);
            grid.Children.Add(label);
            grid.Children.Add(text);
            row++;
        }

        return grid;
    }

    public static Button Button(string text, string glyph, RoutedEventHandler click, bool accent = false)
    {
        var content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        content.Children.Add(Icon(glyph, 14));
        content.Children.Add(new TextBlock { Text = text });
        var button = new Button { Content = content };
        if (accent)
        {
            button.Style = Res<Style>("AccentButtonStyle");
        }

        button.Click += click;
        return button;
    }

    public static StackPanel Row(params UIElement[] children)
    {
        var panel = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        foreach (var child in children)
        {
            panel.Children.Add(child);
        }

        return panel;
    }

    public static StackPanel Bullets(IEnumerable<string> items)
    {
        var panel = new StackPanel { Spacing = 6 };
        foreach (var item in items)
        {
            var grid = new Grid { ColumnSpacing = 8 };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.Children.Add(new TextBlock { Text = "•" });
            var text = new TextBlock { Text = item, TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true };
            Grid.SetColumn(text, 1);
            grid.Children.Add(text);
            panel.Children.Add(grid);
        }

        return panel;
    }

    public static TextBox Monospace(string text, double maxHeight = 420) => new()
    {
        Text = text,
        IsReadOnly = true,
        AcceptsReturn = true,
        TextWrapping = TextWrapping.NoWrap,
        FontFamily = new FontFamily("Cascadia Mono, Consolas"),
        FontSize = 12,
        MaxHeight = maxHeight,
    };

    public static Brush KindBrush(RebootKind kind) => Res<Brush>(kind switch
    {
        RebootKind.BlueScreen or RebootKind.CriticalProcessFailure => "SystemFillColorCriticalBrush",
        RebootKind.UnexpectedShutdown or RebootKind.PowerButtonForced => "SystemFillColorCautionBrush",
        RebootKind.WindowsUpdate => "SystemFillColorAttentionBrush",
        RebootKind.Unknown => "SystemFillColorNeutralBrush",
        _ => "SystemFillColorSuccessBrush",
    });

    public static string KindGlyph(RebootKind kind) => kind switch
    {
        RebootKind.WindowsUpdate => "",
        RebootKind.BlueScreen => "",
        RebootKind.CriticalProcessFailure => "",
        RebootKind.UnexpectedShutdown => "",
        RebootKind.PowerButtonForced => "",
        RebootKind.UserRestart => "",
        RebootKind.ShutdownAndPowerOn => "",
        RebootKind.ResumeFromHibernation => "",
        _ => "",
    };

    /// <summary>A round coloured badge with the kind's icon.</summary>
    public static Border KindBadge(RebootKind kind, double size)
    {
        return new Border
        {
            Width = size,
            Height = size,
            CornerRadius = new CornerRadius(size / 2),
            Background = KindBrush(kind),
            VerticalAlignment = VerticalAlignment.Top,
            Child = new FontIcon
            {
                Glyph = KindGlyph(kind),
                FontSize = size * 0.5,
                Foreground = Res<Brush>("TextOnAccentFillColorPrimaryBrush"),
                FontWeight = FontWeights.SemiBold,
            },
        };
    }

    public static void ShowInExplorer(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true });
            }
            else
            {
                var folder = Directory.Exists(path) ? path : Path.GetDirectoryName(path);
                if (folder is not null)
                {
                    Process.Start(new ProcessStartInfo("explorer.exe", $"\"{folder}\"") { UseShellExecute = true });
                }
            }
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
        }
    }

    public static void Launch(string file, string? arguments = null)
    {
        try
        {
            Process.Start(new ProcessStartInfo(file, arguments ?? "") { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
        }
    }
}
