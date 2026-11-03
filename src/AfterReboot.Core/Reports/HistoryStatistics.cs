using AfterReboot.Core.Analysis;

namespace AfterReboot.Core.Reports;

public sealed record BugCheckCount(uint Code, string Name, int Count, DateTime LastUtc);

public sealed record HistoryStatistics(
    int Boots,
    int Crashes,
    int BlueScreens,
    int UnexpectedShutdowns,
    int Updates,
    int CrashesLast7Days,
    DateTime? FirstBootUtc,
    IReadOnlyList<BugCheckCount> TopBugChecks)
{
    public static HistoryStatistics From(IReadOnlyList<BootRecord> records, DateTime nowUtc)
    {
        var bugChecks = records
            .Where(r => r.BugCheck is not null)
            .GroupBy(r => r.BugCheck!.Code)
            .Select(g => new BugCheckCount(g.Key, g.First().BugCheck!.Descriptor.Name, g.Count(), g.Max(r => r.BootTimeUtc)))
            .OrderByDescending(c => c.Count)
            .ThenByDescending(c => c.LastUtc)
            .ToList();

        return new HistoryStatistics(
            records.Count,
            records.Count(r => r.IsCrash),
            records.Count(r => r.Kind == RebootKind.BlueScreen),
            records.Count(r => r.Kind is RebootKind.UnexpectedShutdown or RebootKind.PowerButtonForced),
            records.Count(r => r.Kind == RebootKind.WindowsUpdate),
            records.Count(r => r.IsCrash && r.BootTimeUtc >= nowUtc.AddDays(-7)),
            records.Count > 0 ? records.Min(r => r.BootTimeUtc) : null,
            bugChecks);
    }
}
