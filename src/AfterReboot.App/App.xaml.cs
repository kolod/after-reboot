using AfterReboot.Core.Localization;
using AfterReboot.Core.Settings;
using AfterReboot.Core.Startup;
using Microsoft.UI.Xaml;

namespace AfterReboot.App;

public partial class App : Application
{
    /// <summary>Only one sign-in instance; a second start from the task (another sign-in) does nothing.</summary>
    private const string StartupMutexName = "AfterReboot.Startup";

    private Mutex? _startupMutex;
    private MainWindow? _window;

    public App()
    {
        InitializeComponent();
    }

    protected override async void OnLaunched(LaunchActivatedEventArgs args)
    {
        var arguments = Environment.GetCommandLineArgs().Skip(1).ToArray();
        var executable = Environment.ProcessPath ?? throw new InvalidOperationException("Unknown executable path.");

        // Elevated helper modes started by the settings page: change the sign-in task and exit without a window.
        if (arguments.Contains(AutostartManager.RegisterArgument))
        {
            var sidIndex = Array.IndexOf(arguments, AutostartManager.RegisterArgument) + 1;
            var sid = sidIndex < arguments.Length ? arguments[sidIndex] : AutostartManager.CurrentUserSid;
            Environment.Exit(AutostartManager.Register(executable, sid).Success ? 0 : 1);
            return;
        }

        if (arguments.Contains(AutostartManager.UnregisterArgument))
        {
            Environment.Exit(AutostartManager.Unregister().Success ? 0 : 1);
            return;
        }

        var model = new AppModel(new SettingsStore(), executable);
        T.SetLanguage(model.Settings.Language);

        if (arguments.Contains(AutostartManager.StartupArgument))
        {
            _startupMutex = new Mutex(true, StartupMutexName, out var created);
            if (!created)
            {
                Environment.Exit(0);
                return;
            }

            await model.LoadAsync();
            if (!ShouldShowAtStartup(model))
            {
                Environment.Exit(0);
                return;
            }
        }

        _window = new MainWindow(model);
        _window.Activate();
        if (model.History.Count == 0)
        {
            await model.LoadAsync();
        }
    }

    /// <summary>Shows the window once per boot, filtered by the user's choice.</summary>
    private static bool ShouldShowAtStartup(AppModel model)
    {
        var latest = model.History.FirstOrDefault();
        if (latest is null || latest.BootTimeUtc == model.Settings.LastShownBootUtc)
        {
            return false;
        }

        model.UpdateSettings(model.Settings with { LastShownBootUtc = latest.BootTimeUtc });
        return model.Settings.StartupDisplay switch
        {
            StartupDisplay.NotableOnly => latest.IsNotable,
            StartupDisplay.CrashesOnly => latest.IsCrash,
            _ => true,
        };
    }
}
