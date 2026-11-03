using System.Diagnostics.Eventing.Reader;
using System.Globalization;

namespace AfterReboot.Core.Events;

/// <summary>Reads the local Windows event logs.</summary>
public sealed class EventLogSource : IEventSource
{
    private sealed record Query(string Log, string Provider, int[] Ids, int MaxCount, bool WithMessage = false);

    // One query per provider keeps each XPath expression simple; the event log service rejects overly complex filters.
    private static readonly Query[] RebootQueries =
    [
        new("System", Providers.KernelGeneral, [Providers.OsStarted, Providers.OsShutdown], 4000),
        new("System", Providers.KernelBoot, [Providers.BootType], 2000),
        new("System", Providers.KernelPower, [Providers.UncleanReboot, Providers.ShutdownTransition], 2000),
        new("System", Providers.EventLog, [Providers.EventLogStarted, Providers.EventLogStopped, Providers.UnexpectedShutdown], 4000),
        new("System", Providers.User32, [Providers.ShutdownInitiated], 2000),
        new("System", Providers.WerSystem, [Providers.BugCheckReport], 500, WithMessage: true),
        new("System", Providers.BugCheckLegacy, [Providers.BugCheckReport], 500, WithMessage: true),
        new("System", Providers.WindowsUpdate, [Providers.UpdateInstalled, Providers.UpdateFailed], 2000),
        new("System", Providers.Whea, [], 300, WithMessage: true),
        new("System", Providers.Display, [4101], 200, WithMessage: true),
        new("System", Providers.Disk, [7, 11, 51, 153], 200, WithMessage: true),
        // 46 and 161: the crash dump could not be written (162, "dump generation succeeded", is left out).
        new("System", Providers.VolMgr, [46, 161], 100, WithMessage: true),
        new("System", Providers.Ntfs, [55, 98, 137], 100, WithMessage: true),
    ];

    public IReadOnlyList<LogEvent> ReadRebootEvents(DateTime sinceUtc, CancellationToken cancellationToken)
    {
        var all = new List<LogEvent>();
        foreach (var query in RebootQueries)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var ids = query.Ids.Length == 0
                ? ""
                : " and (" + string.Join(" or ", query.Ids.Select(id => $"EventID={id}")) + ")";
            var xpath = $"*[System[Provider[@Name='{query.Provider}']{ids} and TimeCreated[@SystemTime>='{FormatTime(sinceUtc)}']]]";
            all.AddRange(Read(query.Log, xpath, query.MaxCount, query.WithMessage, cancellationToken));
        }

        all.Sort((a, b) => a.TimeUtc.CompareTo(b.TimeUtc));
        return all;
    }

    public IReadOnlyList<LogEvent> ReadProblems(DateTime fromUtc, DateTime toUtc, int maxCount, CancellationToken cancellationToken)
    {
        var xpath = "*[System[(Level=1 or Level=2 or Level=3) and TimeCreated[@SystemTime>='" + FormatTime(fromUtc)
            + "' and @SystemTime<='" + FormatTime(toUtc) + "']]]";
        var all = new List<LogEvent>();
        foreach (var log in new[] { "System", "Application" })
        {
            all.AddRange(Read(log, xpath, maxCount, withMessage: true, cancellationToken));
        }

        return [.. all.OrderByDescending(e => e.TimeUtc).Take(maxCount)];
    }

    /// <summary>Reads newest first (so <paramref name="maxCount"/> keeps the most recent records).</summary>
    private static List<LogEvent> Read(string log, string xpath, int maxCount, bool withMessage, CancellationToken cancellationToken)
    {
        var result = new List<LogEvent>();
        try
        {
            var query = new EventLogQuery(log, PathType.LogName, xpath) { ReverseDirection = true };
            using var reader = new EventLogReader(query);
            while (result.Count < maxCount && reader.ReadEvent() is { } record)
            {
                cancellationToken.ThrowIfCancellationRequested();
                using (record)
                {
                    string? message = null;
                    if (withMessage)
                    {
                        try
                        {
                            message = record.FormatDescription();
                        }
                        catch (EventLogException)
                        {
                            // The provider's message file is missing; the raw data is still shown.
                        }
                    }

                    result.Add(EventXmlParser.Parse(record.ToXml(), message?.Trim()));
                }
            }
        }
        catch (EventLogNotFoundException)
        {
        }
        catch (EventLogException)
        {
            // A provider that never wrote to this log, or an unreadable log, yields no events.
        }
        catch (UnauthorizedAccessException)
        {
        }

        return result;
    }

    private static string FormatTime(DateTime utc) =>
        DateTime.SpecifyKind(utc, DateTimeKind.Utc).ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture);
}
