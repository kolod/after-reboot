namespace AfterReboot.Core.Events;

public interface IEventSource
{
    /// <summary>Boot, shutdown, crash, update and hardware-signal events since <paramref name="sinceUtc"/>, oldest first.</summary>
    IReadOnlyList<LogEvent> ReadRebootEvents(DateTime sinceUtc, CancellationToken cancellationToken);

    /// <summary>
    /// Critical, error and warning events from the System and Application logs between the two times, newest first,
    /// with their messages.
    /// </summary>
    IReadOnlyList<LogEvent> ReadProblems(DateTime fromUtc, DateTime toUtc, int maxCount, CancellationToken cancellationToken);
}
