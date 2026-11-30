namespace BusPing.Services.Interfaces;

/// <summary>
/// Schedules the background watcher around each watch's active window, so the
/// user does not have to open the app and press Start.
/// </summary>
public interface IWatchScheduler
{
    /// <summary>Rebuilds the alarms for every stored watch.</summary>
    Task RescheduleAllAsync(CancellationToken cancellationToken = default);

    /// <summary>Schedules the next start/stop pair for a single watch.</summary>
    Task ScheduleNextAsync(Guid watchId, CancellationToken cancellationToken = default);

    /// <summary>Removes any pending alarms for a watch.</summary>
    void Cancel(Guid watchId);
}
