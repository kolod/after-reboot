using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;

namespace AfterReboot.App.Views;

/// <summary>A scrollable page whose content is rebuilt from <see cref="AppModel"/> after each reload.</summary>
public abstract partial class AppPage : UserControl
{
    protected AppPage(AppModel model, MainWindow window, bool scroll = true)
    {
        Model = model;
        Window = window;
        Body = new StackPanel { Spacing = 12, Padding = new Thickness(24, 16, 24, 24), MaxWidth = 1200 };
        Content = scroll
            ? new ScrollViewer { Content = Body, HorizontalScrollMode = ScrollMode.Disabled }
            : Body;
    }

    protected AppModel Model { get; }

    protected MainWindow Window { get; }

    protected StackPanel Body { get; }

    public abstract void Refresh();

    protected static InfoBar Info(string title, string message, InfoBarSeverity severity, ButtonBase? action = null) => new()
    {
        Title = title,
        Message = message,
        Severity = severity,
        IsOpen = true,
        IsClosable = true,
        ActionButton = action,
    };
}
