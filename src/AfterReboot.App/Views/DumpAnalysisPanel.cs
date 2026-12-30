using AfterReboot.Core.Analysis;
using AfterReboot.Core.Dumps;
using AfterReboot.Core.Localization;
using AfterReboot.Core.Reports;
using AfterReboot.Core.Settings;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace AfterReboot.App.Views;

/// <summary>"Analyze with WinDbg" button with its result: the faulting module and the full <c>!analyze -v</c> output.</summary>
internal static class DumpAnalysisPanel
{
    public static UIElement Create(string dumpPath, AppModel model)
    {
        var panel = new StackPanel { Spacing = 8 };
        var result = new StackPanel { Spacing = 8 };
        var progress = new ProgressRing { IsActive = false, Width = 20, Height = 20, Visibility = Visibility.Collapsed };
        Button? analyze = null;

        analyze = Ui.Button(T.Get("Action_AnalyzeDump"), "", async (_, _) =>
        {
            if (model.CdbPath is not { } cdb)
            {
                return;
            }

            analyze!.IsEnabled = false;
            progress.IsActive = true;
            progress.Visibility = Visibility.Visible;
            result.Children.Clear();
            result.Children.Add(Ui.Secondary(T.Get("Dump_Analyzing")));
            try
            {
                var analysis = await DumpDebugger.AnalyzeAsync(cdb, dumpPath, AppPaths.SymbolCache, CancellationToken.None);
                result.Children.Clear();
                if (analysis.Succeeded)
                {
                    result.Children.Add(Ui.KeyValues(
                    [
                        (T.Get("Dump_Module"), analysis.ModuleName),
                        (T.Get("Dump_Image"), analysis.ImageName),
                        (T.Get("Dump_Process"), analysis.ProcessName),
                        (T.Get("Dump_Symbol"), analysis.SymbolName),
                        (T.Get("Dump_Bucket"), analysis.FailureBucket),
                        (T.Get("Field_Processor"), analysis.Processor is { } cpu
                            ? BootDescriber.CoreText(CoreAnalyzer.FromProcessor(cpu, model.Topology)) : null),
                    ]));
                }
                else
                {
                    result.Children.Add(Ui.Text(T.Get("Dump_AnalysisFailed")));
                }

                result.Children.Add(new Expander
                {
                    Header = T.Get("Dump_FullOutput"),
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    HorizontalContentAlignment = HorizontalAlignment.Stretch,
                    Content = Ui.Monospace(analysis.FullOutput),
                });
            }
            catch (Exception ex)
            {
                result.Children.Clear();
                result.Children.Add(Ui.Text(T.F("Dump_AnalysisError", ex.Message)));
            }
            finally
            {
                analyze.IsEnabled = true;
                progress.IsActive = false;
                progress.Visibility = Visibility.Collapsed;
            }
        });

        var open = Ui.Button(T.Get("Action_ShowInExplorer"), "", (_, _) => Ui.ShowInExplorer(dumpPath));
        analyze.IsEnabled = model.CdbPath is not null;
        panel.Children.Add(Ui.Row(open, analyze, progress));
        if (model.CdbPath is null)
        {
            panel.Children.Add(Ui.Secondary(T.Get("Dump_NoDebugger")));
        }

        panel.Children.Add(result);
        return panel;
    }
}
