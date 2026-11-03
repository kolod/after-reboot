using System.Runtime.InteropServices;
using AfterReboot.App.Views;
using AfterReboot.Core.Localization;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Graphics;

namespace AfterReboot.App;

public sealed partial class MainWindow : Window
{
    private readonly AppModel _model;
    private readonly Dictionary<string, AppPage> _pages;

    public MainWindow(AppModel model)
    {
        _model = model;
        InitializeComponent();

        Title = T.Get("App_Title");
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);
        AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "AppIcon.ico"));
        ResizeForDpi(1180, 860);

        if (Nav.SettingsItem is NavigationViewItem settingsItem)
        {
            settingsItem.Content = T.Get("Nav_Settings");
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(settingsItem, T.Get("Nav_Settings"));
            ToolTipService.SetToolTip(settingsItem, T.Get("Nav_Settings"));
        }

        _pages = new Dictionary<string, AppPage>
        {
            ["last"] = new LastBootPage(model, this),
            ["history"] = new HistoryPage(model, this),
            ["dumps"] = new DumpsPage(model, this),
            ["settings"] = new SettingsPage(model, this),
        };
        foreach (var page in _pages.Values)
        {
            page.Visibility = Visibility.Collapsed;
            PageHost.Children.Add(page);
        }

        model.Reloaded += (_, _) => RefreshPages();
        RefreshPages();
        Nav.SelectedItem = NavLast;
    }

    /// <summary>Window handle for pickers and dialogs.</summary>
    public nint Handle => WinRT.Interop.WindowNative.GetWindowHandle(this);

    public void Navigate(string tag)
    {
        Nav.SelectedItem = tag == "settings"
            ? Nav.SettingsItem
            : Nav.MenuItems.OfType<NavigationViewItem>().FirstOrDefault(i => (string)i.Tag == tag);
    }

    public void RefreshPages()
    {
        foreach (var page in _pages.Values)
        {
            page.Refresh();
        }
    }

    private void OnNavigationChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        var tag = args.IsSettingsSelected ? "settings" : (args.SelectedItem as NavigationViewItem)?.Tag as string ?? "last";
        foreach (var (key, page) in _pages)
        {
            page.Visibility = key == tag ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    private void ResizeForDpi(int width, int height)
    {
        var scale = GetDpiForWindow(Handle) / 96.0;
        var size = new SizeInt32((int)(width * scale), (int)(height * scale));
        var area = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Nearest).WorkArea;
        size.Width = Math.Min(size.Width, area.Width);
        size.Height = Math.Min(size.Height, area.Height);
        AppWindow.MoveAndResize(new RectInt32(
            area.X + (area.Width - size.Width) / 2,
            area.Y + (area.Height - size.Height) / 2,
            size.Width,
            size.Height));
    }

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(nint hwnd);
}
