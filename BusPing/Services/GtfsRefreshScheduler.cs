using BusPing.Services.Interfaces;
using Microsoft.Extensions.Logging;

namespace BusPing.Services;

public sealed class GtfsRefreshScheduler : IGtfsRefreshScheduler
{
    public static readonly TimeSpan RefreshInterval = TimeSpan.FromHours(24);

    private readonly IGtfsService _gtfs;
    private readonly IWatchScheduleSynchronizer _scheduleSync;
    private readonly ILogger<GtfsRefreshScheduler> _logger;

    public GtfsRefreshScheduler(
        IGtfsService gtfs,
        IWatchScheduleSynchronizer scheduleSync,
        ILogger<GtfsRefreshScheduler> logger)
    {
        _gtfs = gtfs;
        _scheduleSync = scheduleSync;
        _logger = logger;
    }

    public async Task EnsureDailyRefreshAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            var lastSeconds = Preferences.Get(GtfsService.LastDownloadKey, 0L);
            var last = lastSeconds > 0
                ? DateTimeOffset.FromUnixTimeSeconds(lastSeconds)
                : DateTimeOffset.MinValue;

            if (DateTimeOffset.UtcNow - last < RefreshInterval)
            {
                _logger.LogInformation(
                    "Daily GTFS check skipped; last download {Last:u}", last);
                return;
            }

            _logger.LogInformation("Starting daily GTFS refresh");
            await _gtfs.LoadAsync(forceRefresh: true, cancellationToken);

            var snapped = await _scheduleSync.SnapToCurrentScheduleAsync(cancellationToken);
            _logger.LogInformation(
                "Daily GTFS refresh finished; {Snapped} watch schedule(s) re-aligned", snapped);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // The timestamp is only written after a successful download, so the
            // next launch will try again.
            _logger.LogWarning(ex, "Daily GTFS refresh failed");
        }
    }
}
