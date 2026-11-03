using System.Reflection;
using AfterReboot.Core.Localization;
using AfterReboot.Core.Settings;
using AfterReboot.Core.Startup;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace AfterReboot.App.Views;

public sealed partial class SettingsPage(AppModel model, MainWindow window) : AppPage(model, window)
{
    private bool _building;

    public override void Refresh()
    {
        _building = true;
        Body.Children.Clear();
        Body.Children.Add(Ui.Text(T.Get("Nav_Settings"), "SubtitleTextBlockStyle"));

        // Autostart via Task Scheduler.
        var status = Ui.Secondary(AutostartStatus());
        var toggle = new ToggleSwitch
        {
            Header = T.Get("Settings_Autostart"),
            IsOn = Model.Autostart == AutostartState.Registered,
        };
        toggle.Toggled += async (_, _) =>
        {
            if (_building)
            {
                return;
            }

            toggle.IsEnabled = false;
            var executable = Model.ExecutablePath;
            var sid = AutostartManager.CurrentUserSid;
            var turnOn = toggle.IsOn;
            var elevated = Model.IsElevated;
            var ok = await Task.Run(() => elevated
                ? (turnOn ? AutostartManager.Register(executable, sid).Success : AutostartManager.Unregister().Success)
                : AutostartManager.RunElevated(executable, turnOn
                    ? [AutostartManager.RegisterArgument, sid]
                    : [AutostartManager.UnregisterArgument]));
            await Task.Run(Model.RefreshAutostartState);
            if (!ok)
            {
                status.Text = T.Get("Settings_AutostartFailed");
            }

            _building = true;
            toggle.IsOn = Model.Autostart == AutostartState.Registered;
            _building = false;
            toggle.IsEnabled = true;
            if (ok)
            {
                status.Text = AutostartStatus();
            }

            Window.RefreshPages();
        };
        Body.Children.Add(Ui.Card(Stack(toggle, Ui.Secondary(T.Get("Settings_AutostartHint")), status)));

        // Which boots open the window.
        var display = new ComboBox { Header = T.Get("Settings_StartupDisplay"), MinWidth = 320 };
        display.Items.Add(T.Get("Display_EveryBoot"));
        display.Items.Add(T.Get("Display_NotableOnly"));
        display.Items.Add(T.Get("Display_CrashesOnly"));
        display.SelectedIndex = (int)Model.Settings.StartupDisplay;
        display.SelectionChanged += (_, _) =>
        {
            if (!_building && display.SelectedIndex >= 0)
            {
                Model.UpdateSettings(Model.Settings with { StartupDisplay = (StartupDisplay)display.SelectedIndex });
            }
        };

        var days = new NumberBox
        {
            Header = T.Get("Settings_HistoryDays"),
            Minimum = 1,
            Maximum = 3650,
            Value = Model.Settings.HistoryDays,
            SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Inline,
            SmallChange = 7,
            MinWidth = 200,
            HorizontalAlignment = HorizontalAlignment.Left,
        };
        days.ValueChanged += async (_, args) =>
        {
            if (!_building && !double.IsNaN(args.NewValue))
            {
                Model.UpdateSettings(Model.Settings with { HistoryDays = (int)args.NewValue });
                await Model.LoadAsync();
            }
        };

        var language = new ComboBox { Header = T.Get("Settings_Language"), MinWidth = 320 };
        var languages = new[] { "auto", "uk", "en" };
        language.Items.Add(T.Get("Language_Auto"));
        language.Items.Add("Українська");
        language.Items.Add("English");
        language.SelectedIndex = Math.Max(0, Array.IndexOf(languages, Model.Settings.Language));
        var languageNote = Ui.Secondary("");
        language.SelectionChanged += (_, _) =>
        {
            if (!_building && language.SelectedIndex >= 0)
            {
                Model.UpdateSettings(Model.Settings with { Language = languages[language.SelectedIndex] });
                languageNote.Text = T.Get("Settings_LanguageRestart");
            }
        };

        Body.Children.Add(Ui.Card(Stack(display, days, language, languageNote)));

        // Shortcuts to Windows tools.
        Body.Children.Add(Ui.Section(T.Get("Settings_Tools"), "",
            Ui.Row(
                Ui.Button(T.Get("Action_EventViewer"), "", (_, _) => Ui.Launch("eventvwr.msc")),
                Ui.Button(T.Get("Action_Reliability"), "", (_, _) => Ui.Launch("perfmon.exe", "/rel")),
                Ui.Button(T.Get("Action_DumpSettings"), "", (_, _) => Ui.Launch("SystemPropertiesAdvanced.exe")),
                Ui.Button(T.Get("Action_WindowsUpdate"), "", (_, _) => Ui.Launch("ms-settings:windowsupdate-history")))));

        var version = Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "1.0.0";
        Body.Children.Add(Ui.Card(Stack(
            Ui.Text(T.Get("App_Title"), "BodyStrongTextBlockStyle"),
            Ui.Secondary(T.F("About_Version", version)),
            Ui.Secondary(T.F("About_Paths", Model.ExecutablePath, AppPaths.DataFolder)),
            Ui.Secondary(Model.IsElevated ? T.Get("About_Elevated") : T.Get("About_NotElevated")))));
        _building = false;
    }

    private string AutostartStatus() => Model.Autostart switch
    {
        AutostartState.Registered => T.Get("Autostart_On"),
        AutostartState.RegisteredForOtherPath => T.Get("Autostart_OtherPath"),
        _ => T.Get("Autostart_Off"),
    };

    private static StackPanel Stack(params UIElement[] children)
    {
        var panel = new StackPanel { Spacing = 12 };
        foreach (var child in children)
        {
            panel.Children.Add(child);
        }

        return panel;
    }
}
