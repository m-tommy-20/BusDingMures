namespace BusPing.Services.Interfaces;

/// <summary>
/// Refreshes the static GTFS feed at most once a day, in the background at app
/// start, so timetable changes are picked up without opening Settings.
/// </summary>
public interface IGtfsRefreshScheduler
{
    Task EnsureDailyRefreshAsync(CancellationToken cancellationToken = default);
}
