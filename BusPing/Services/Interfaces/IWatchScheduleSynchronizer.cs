namespace BusPing.Services.Interfaces;

/// <summary>
/// Re-aligns saved departure times with the current GTFS feed. Timetables change
/// a few times a year; without this, old watches would silently stop matching.
/// </summary>
public interface IWatchScheduleSynchronizer
{
    /// <summary>Returns the number of watches whose stored departures changed.</summary>
    Task<int> SnapToCurrentScheduleAsync(CancellationToken cancellationToken = default);
}
