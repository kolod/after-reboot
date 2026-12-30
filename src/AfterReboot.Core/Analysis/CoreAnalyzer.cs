using System.Globalization;
using AfterReboot.Core.Dumps;
using AfterReboot.Core.Events;
using AfterReboot.Core.Hardware;

namespace AfterReboot.Core.Analysis;

public enum CoreEvidenceKind
{
    /// <summary>The processor that raised the stop error, from the minidump.</summary>
    DumpProcessor,

    /// <summary>The processor that stopped responding (CLOCK_WATCHDOG_TIMEOUT); the dump comes from a healthy one.</summary>
    HungProcessor,

    /// <summary>The processor whose machine-check bank reported a hardware error.</summary>
    Whea,
}

/// <summary>
/// A physical core, or only the raw processor number or APIC ID when it is not part of the current topology
/// (for example after a CPU replacement).
/// </summary>
public sealed record CoreLocation(CpuCore? Core, int? LogicalProcessor, uint? ApicId);

public sealed record CoreEvidence(CoreEvidenceKind Kind, CoreLocation Location, int Count);

public sealed record CoreCount(CoreLocation Location, int Crashes, int HardwareErrors, DateTime LastUtc);

/// <param name="Cores">Cores with at least one crash or hardware error, the most affected first.</param>
/// <param name="LocatedCrashes">Blue screens whose processor is known.</param>
/// <param name="Suspect">The core that stands out, if any.</param>
public sealed record CoreStatistics(IReadOnlyList<CoreCount> Cores, int LocatedCrashes, int BlueScreens, CoreCount? Suspect)
{
    public static CoreStatistics Empty { get; } = new([], 0, 0, null);
}

/// <summary>Finds the physical core behind crashes and hardware errors. Pure logic, like <see cref="RebootAnalyzer"/>.</summary>
public static class CoreAnalyzer
{
    private const uint ClockWatchdogTimeout = 0x101;
    private const int MinSuspectErrors = 2;
    private const int MinSuspectCrashes = 3;

    /// <summary>What is known about the core for one boot: the crash itself first, then hardware errors.</summary>
    public static IReadOnlyList<CoreEvidence> Locate(BootRecord record, IReadOnlyList<DumpFileInfo> dumps, CpuTopology topology)
    {
        var result = new List<CoreEvidence>();
        if (LocateCrash(record, dumps, topology) is { } crash)
        {
            result.Add(crash);
        }

        result.AddRange(record.Signals
            .Select(e => LocateHardwareError(e, topology))
            .OfType<CoreLocation>()
            .GroupBy(l => l)
            .Select(g => new CoreEvidence(CoreEvidenceKind.Whea, g.Key, g.Count()))
            .OrderByDescending(e => e.Count));
        return result;
    }

    public static CoreStatistics Summarize(
        IReadOnlyList<BootRecord> history,
        IReadOnlyList<DumpFileInfo> dumps,
        IReadOnlyList<LogEvent> events,
        CpuTopology topology)
    {
        var crashes = history
            .Select(r => (Location: LocateCrash(r, dumps, topology)?.Location, Time: r.ShutdownTimeUtc ?? r.BootTimeUtc))
            .Where(c => c.Location is not null)
            .Select(c => (Location: c.Location!, c.Time, IsCrash: true))
            .ToList();
        var errors = events
            .Select(e => (Location: LocateHardwareError(e, topology), Time: e.TimeUtc))
            .Where(e => e.Location is not null)
            .Select(e => (Location: e.Location!, e.Time, IsCrash: false))
            .ToList();

        var cores = crashes.Concat(errors)
            .GroupBy(x => x.Location)
            .Select(g => new CoreCount(g.Key, g.Count(x => x.IsCrash), g.Count(x => !x.IsCrash), g.Max(x => x.Time)))
            .OrderByDescending(c => c.HardwareErrors)
            .ThenByDescending(c => c.Crashes)
            .ThenByDescending(c => c.LastUtc)
            .ToList();

        // A reported hardware error is much stronger evidence than the place where a software-visible crash surfaced.
        var suspect = cores.FirstOrDefault(c => c.HardwareErrors >= MinSuspectErrors && c.HardwareErrors * 2 > errors.Count)
            ?? cores.FirstOrDefault(c => c.Crashes >= MinSuspectCrashes && c.Crashes * 2 > crashes.Count);
        return new CoreStatistics(cores, crashes.Count, history.Count(r => r.BugCheck is not null), suspect);
    }

    private static CoreEvidence? LocateCrash(BootRecord record, IReadOnlyList<DumpFileInfo> dumps, CpuTopology topology)
    {
        if (record.BugCheck is not { } bugCheck)
        {
            return null;
        }

        if (bugCheck.Code == ClockWatchdogTimeout)
        {
            // Parameter 4 is the hung processor, but some versions leave it 0, so 0 is not trusted.
            return bugCheck.Parameters.Count > 3 && bugCheck.Parameters[3] is > 0 and < 4096 and var hung
                ? new CoreEvidence(CoreEvidenceKind.HungProcessor, FromProcessor((int)hung, topology), 1)
                : null;
        }

        var dump = bugCheck.DumpPath is { } path
            ? dumps.FirstOrDefault(d => string.Equals(d.Path, path, StringComparison.OrdinalIgnoreCase))
            : null;
        // MEMORY.DMP is overwritten by every crash, so the stop code has to match too.
        return dump is { Processor: { } processor } && dump.BugCheckCode == bugCheck.Code
            ? new CoreEvidence(CoreEvidenceKind.DumpProcessor, FromProcessor(processor, topology), 1)
            : null;
    }

    internal static CoreLocation? LocateHardwareError(LogEvent e, CpuTopology topology)
    {
        if (!e.IsFrom(Providers.Whea)
            || !uint.TryParse(e.Get("ApicId"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var apicId)
            || IsSharedError(RebootAnalyzer.ParseNumber(e.Get("MciStat"))))
        {
            return null;
        }

        return topology.FindByApicId(apicId) is { } core
            ? new CoreLocation(core, null, null)
            : new CoreLocation(null, null, apicId);
    }

    /// <summary>
    /// Memory controller (0000 0000 1MMM CCCC) and bus/interconnect (0000 1PPT RRRR IILL) machine-check codes: any core
    /// may report them, so they say nothing about that core. Bit 12 is the "corrected error filtering" flag.
    /// </summary>
    internal static bool IsSharedError(ulong status)
    {
        var code = (uint)status & 0xEFFF;
        return (code & 0xFF80) == 0x0080 || (code & 0xF800) == 0x0800;
    }

    public static CoreLocation FromProcessor(int number, CpuTopology topology) =>
        topology.FindByLogicalProcessor(number) is { } core
            ? new CoreLocation(core, null, null)
            : new CoreLocation(null, number, null);
}
