using System.Globalization;
using AfterReboot.Core.Analysis;
using AfterReboot.Core.Dumps;
using AfterReboot.Core.Localization;
using AfterReboot.Core.Reports;
using AfterReboot.Core.Startup;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace AfterReboot.App.Views;

/// <summary>Kernel crash dumps (minidumps, MEMORY.DMP, live kernel reports) with the stop code and WinDbg analysis.</summary>
public sealed partial class DumpsPage(AppModel model, MainWindow window) : AppPage(model, window)
{
    public override void Refresh()
    {
        Body.Children.Clear();
        Body.Children.Add(Ui.Text(T.Get("Dumps_Title"), "SubtitleTextBlockStyle"));
        Body.Children.Add(Ui.Secondary(T.Get("Dumps_Explanation")));

        if (Model.DumpsAccessDenied && !Model.IsElevated)
        {
            var restart = new Button { Content = T.Get("Action_RestartAsAdmin") };
            restart.Click += (_, _) => RestartElevated(Model);
            Body.Children.Add(Info(T.Get("Dumps_DeniedTitle"), T.Get("Dumps_DeniedMessage"), InfoBarSeverity.Warning, restart));
        }

        if (Model.CdbPath is null)
        {
            var link = new HyperlinkButton
            {
                Content = T.Get("Action_GetDebugger"),
                NavigateUri = new Uri("https://learn.microsoft.com/windows-hardware/drivers/debugger/"),
            };
            Body.Children.Add(Info(T.Get("Dumps_NoDebuggerTitle"), T.Get("Dump_NoDebugger"), InfoBarSeverity.Informational, link));
        }

        var buttons = Ui.Row(
            Ui.Button(T.Get("Action_OpenMinidumpFolder"), "", (_, _) =>
                Ui.ShowInExplorer(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Minidump"))),
            Ui.Button(T.Get("Action_DumpSettings"), "", (_, _) => Ui.Launch("SystemPropertiesAdvanced.exe")),
            Ui.Button(T.Get("Action_MemoryDiagnostic"), "", (_, _) => Ui.Launch("mdsched.exe")));
        Body.Children.Add(buttons);

        if (Model.Dumps.Count == 0)
        {
            Body.Children.Add(Ui.Card(Ui.Text(T.Get(Model.DumpsAccessDenied ? "Dumps_NoneDenied" : "Dumps_None"))));
            return;
        }

        foreach (var dump in Model.Dumps)
        {
            Body.Children.Add(DumpCard(dump));
        }
    }

    private Border DumpCard(DumpFileInfo dump)
    {
        var content = new StackPanel { Spacing = 8 };
        var title = dump.BugCheckCode is { } code
            ? $"{BugCheckCatalog.FormatCode(code)} {dump.Descriptor?.Name}".Trim()
            : T.Get(dump.AccessDenied ? "Dumps_NoAccess" : "Dumps_UnknownFormat");
        content.Children.Add(Ui.Text(title, "BodyStrongTextBlockStyle", selectable: true));
        if (dump.Descriptor is { } descriptor)
        {
            content.Children.Add(Ui.Secondary(BootDescriber.CategoryText(descriptor.Category)));
        }

        content.Children.Add(Ui.KeyValues(
        [
            (T.Get("Field_File"), dump.Path),
            (T.Get("Field_DumpKind"), T.Get("DumpKind_" + dump.Kind)),
            (T.Get("Field_Created"), T.Time(dump.LastWriteUtc)),
            (T.Get("Field_Processor"), dump.Processor is { } cpu ? BootDescriber.CoreText(CoreAnalyzer.FromProcessor(cpu, Model.Topology)) : null),
            (T.Get("Field_Size"), T.Size(dump.Size)),
            (T.Get("Field_Parameters"), dump.Parameters.Count == 0 ? null : string.Join(", ",
                dump.Parameters.Select(p => "0x" + p.ToString("X", CultureInfo.InvariantCulture)))),
        ]));
        content.Children.Add(DumpAnalysisPanel.Create(dump.Path, Model));
        return Ui.Card(content);
    }

    internal static void RestartElevated(AppModel model)
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(model.ExecutablePath)
            {
                UseShellExecute = true,
                Verb = "runas",
            });
            Microsoft.UI.Xaml.Application.Current.Exit();
        }
        catch (System.ComponentModel.Win32Exception)
        {
            // UAC declined: keep running without elevation.
        }
    }
}
