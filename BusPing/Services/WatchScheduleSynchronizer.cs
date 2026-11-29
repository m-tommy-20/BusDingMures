using BusPing.Models;
using BusPing.Services.Interfaces;
using Microsoft.Extensions.Logging;

namespace BusPing.Services;

public sealed class WatchScheduleSynchronizer : IWatchScheduleSynchronizer
{
    private const int SnapToleranceMinutes = 20;

    private readonly IGtfsService _gtfs;
    private readonly IWatchRepository _watches;
    private readonly ILogger<WatchScheduleSynchronizer> _logger;

    public WatchScheduleSynchronizer(
        IGtfsService gtfs, IWatchRepository watches, ILogger<WatchScheduleSynchronizer> logger)
    {
        _gtfs = gtfs;
        _watches = watches;
        _logger = logger;
    }

    public async Task<int> SnapToCurrentScheduleAsync(CancellationToken cancellationToken = default)
    {
        GtfsData data;
        try
        {
            data = await _gtfs.LoadAsync(cancellationToken: cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // A missing feed must never break the dashboard.
            return 0;
        }

        var watches = await _watches.GetAllAsync(cancellationToken);
        var changed = 0;

        foreach (var watch in watches.Where(w => w.DepartureMinutes.Count > 0))
        {
            var departures = CollectDepartures(data, watch);
            if (departures.Count == 0)
            {
                continue;
            }

            var snapped = watch.DepartureMinutes
                .Select(stored => Nearest(departures, stored))
                .Where(minutes => minutes is not null)
                .Select(minutes => minutes!.Value)
                .Distinct()
                .OrderBy(minutes => minutes)
                .ToList();

            if (snapped.Count == 0 || snapped.SequenceEqual(watch.DepartureMinutes))
            {
                continue;
            }

            _logger.LogInformation(
                "Watch {Name}: departures {Old} -> {New}",
                watch.Name,
                string.Join(", ", watch.DepartureMinutes),
                string.Join(", ", snapped));

            watch.DepartureMinutes = snapped;
            watch.WindowStartMinutes = Math.Max(0, snapped[0] - 45);
            watch.WindowEndMinutes = Math.Min(1439, snapped[^1] + 90);
            await _watches.UpsertAsync(watch, cancellationToken);
            changed++;
        }

        return changed;
    }

    private static int? Nearest(IReadOnlyList<int> departures, int stored)
    {
        var nearest = departures.OrderBy(d => Math.Abs(d - stored)).First();
        return Math.Abs(nearest - stored) <= SnapToleranceMinutes ? nearest : stored;
    }

    private static List<int> CollectDepartures(GtfsData data, WatchRule watch)
    {
        var result = new HashSet<int>();

        foreach (var trip in data.Trips.Values.Where(t =>
                     t.RouteId == watch.RouteId && t.DirectionId == watch.DirectionId))
        {
            var call = data.StopTimes(trip.Id)
                .Where(c => c.StopId == watch.BoardingStopId)
                .OrderBy(c => Math.Abs(c.Sequence - watch.BoardingSequence))
                .FirstOrDefault();

            if (call is not null && call.DepartureSeconds > 0)
            {
                result.Add(call.DepartureSeconds / 60 % (24 * 60));
            }
        }

        return result.OrderBy(minutes => minutes).ToList();
    }
}
