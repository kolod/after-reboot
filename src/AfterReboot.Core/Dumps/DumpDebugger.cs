using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace AfterReboot.Core.Dumps;

public sealed record DumpAnalysis(
    string? ModuleName,
    string? ImageName,
    string? ProcessName,
    string? SymbolName,
    string? FailureBucket,
    string FullOutput,
    bool Succeeded,
    int? Processor = null);

/// <summary>
/// Runs <c>cdb.exe !analyze -v</c> from the Debugging Tools for Windows (Windows SDK) to find the faulting driver.
/// Symbols are downloaded from the Microsoft symbol server into a local cache.
/// </summary>
public static partial class DumpDebugger
{
    [GeneratedRegex(@"^(?<key>MODULE_NAME|IMAGE_NAME|PROCESS_NAME|SYMBOL_NAME|FAILURE_BUCKET_ID):\s*(?<value>.+)$", RegexOptions.Multiline)]
    private static partial Regex KeyLine();

    /// <summary>The kernel debugger prompt starts with the current processor: <c>14: kd&gt;</c>.</summary>
    [GeneratedRegex(@"^(?<cpu>\d{1,4}): kd>", RegexOptions.Multiline)]
    private static partial Regex Prompt();

    public static string? FindCdb()
    {
        var arch = RuntimeInformation.OSArchitecture == Architecture.Arm64 ? "arm64" : "x64";
        var candidates = new List<string>();
        foreach (var root in new[]
                 {
                     Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                     Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                 })
        {
            if (!string.IsNullOrEmpty(root))
            {
                candidates.Add(Path.Combine(root, "Windows Kits", "10", "Debuggers", arch, "cdb.exe"));
            }
        }

        foreach (var folder in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            candidates.Add(Path.Combine(folder.Trim('"'), "cdb.exe"));
        }

        return candidates.FirstOrDefault(File.Exists);
    }

    public static async Task<DumpAnalysis> AnalyzeAsync(string cdbPath, string dumpPath, string symbolCache, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(symbolCache);
        var start = new ProcessStartInfo(cdbPath)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
        };
        start.ArgumentList.Add("-z");
        start.ArgumentList.Add(dumpPath);
        start.ArgumentList.Add("-c");
        start.ArgumentList.Add("!analyze -v; q");
        start.Environment["_NT_SYMBOL_PATH"] = $"srv*{symbolCache}*https://msdl.microsoft.com/download/symbols";

        using var process = Process.Start(start) ?? throw new InvalidOperationException("cdb.exe did not start.");
        var output = process.StandardOutput.ReadToEndAsync(cancellationToken);
        var error = process.StandardError.ReadToEndAsync(cancellationToken);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromMinutes(10));
        try
        {
            await process.WaitForExitAsync(timeout.Token);
        }
        catch (OperationCanceledException)
        {
            try
            {
                process.Kill(entireProcessTree: true);
            }
            catch (InvalidOperationException)
            {
            }

            throw;
        }

        var text = (await output) + (await error);
        return Parse(text, process.ExitCode == 0);
    }

    internal static DumpAnalysis Parse(string text, bool exitedCleanly)
    {
        var values = new Dictionary<string, string>();
        foreach (Match match in KeyLine().Matches(text))
        {
            values.TryAdd(match.Groups["key"].Value, match.Groups["value"].Value.Trim());
        }

        string? Value(string key) => values.TryGetValue(key, out var v) ? v : null;
        return new DumpAnalysis(
            Value("MODULE_NAME"),
            Value("IMAGE_NAME"),
            Value("PROCESS_NAME"),
            Value("SYMBOL_NAME"),
            Value("FAILURE_BUCKET_ID"),
            text,
            exitedCleanly && values.Count > 0,
            Prompt().Match(text) is { Success: true } prompt ? int.Parse(prompt.Groups["cpu"].Value, CultureInfo.InvariantCulture) : null);
    }
}
