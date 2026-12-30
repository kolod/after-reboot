using AfterReboot.Core.Analysis;
using AfterReboot.Core.Dumps;
using AfterReboot.Core.Events;
using AfterReboot.Core.Hardware;
using AfterReboot.Core.Settings;
using AfterReboot.Core.Startup;

namespace AfterReboot.App;

/// <summary>State shared by the pages: the analysed boot history, crash dumps, settings and the sign-in task.</summary>
public sealed class AppModel(SettingsStore store, string executablePath)
{
    public string ExecutablePath { get; } = executablePath;

    public AppSettings Settings { get; private set; } = store.Load();

    public IEventSource Events { get; } = new EventLogSource();

    public IReadOnlyList<BootRecord> History { get; private set; } = [];

    public IReadOnlyList<DumpFileInfo> Dumps { get; private set; } = [];

    public CpuTopology Topology { get; private set; } = CpuTopology.Empty;

    public CoreStatistics Cores { get; private set; } = CoreStatistics.Empty;

    public bool DumpsAccessDenied { get; private set; }

    public string? CdbPath { get; private set; }

    public AutostartState Autostart { get; private set; }

    public bool IsElevated { get; } = AutostartManager.IsElevated;

    public bool IsLoading { get; private set; }

    /// <summary>At least one load has finished (successfully or not).</summary>
    public bool HasLoaded { get; private set; }

    public string? LoadError { get; private set; }

    /// <summary>Raised on the calling (UI) thread after <see cref="LoadAsync"/>.</summary>
    public event EventHandler? Reloaded;

    public async Task LoadAsync()
    {
        if (IsLoading)
        {
            return;
        }

        IsLoading = true;
        try
        {
            var since = DateTime.UtcNow.AddDays(-Math.Clamp(Settings.HistoryDays, 1, 3650));
            var (history, dumps, topology, cores, denied, cdb, autostart) = await Task.Run(() =>
            {
                var events = Events.ReadRebootEvents(since, CancellationToken.None);
                var dumpFiles = DumpScanner.Scan();
                var boots = RebootAnalyzer.Analyze(events);
                var cpu = CpuTopology.Read();
                return (
                    boots,
                    dumpFiles,
                    cpu,
                    CoreAnalyzer.Summarize(boots, dumpFiles, events, cpu),
                    DumpScanner.MinidumpFolderDenied() || dumpFiles.Any(d => d.AccessDenied),
                    DumpDebugger.FindCdb(),
                    AutostartManager.GetState(ExecutablePath));
            });
            History = history;
            Dumps = dumps;
            Topology = topology;
            Cores = cores;
            DumpsAccessDenied = denied;
            CdbPath = cdb;
            Autostart = autostart;
            LoadError = null;
        }
        catch (Exception ex)
        {
            LoadError = ex.Message;
        }
        finally
        {
            IsLoading = false;
            HasLoaded = true;
        }

        Reloaded?.Invoke(this, EventArgs.Empty);
    }

    public void RefreshAutostartState() => Autostart = AutostartManager.GetState(ExecutablePath);

    public void UpdateSettings(AppSettings settings)
    {
        Settings = settings;
        try
        {
            store.Save(settings);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Settings stay in memory for this run.
        }
    }
}
