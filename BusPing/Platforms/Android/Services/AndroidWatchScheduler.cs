using Android.App;
using Android.Content;
using BusPing.Models;
using BusPing.Services.Interfaces;
using Microsoft.Extensions.Logging;

namespace BusPing.Services.Android;

/// <summary>
/// Uses AlarmManager to start the foreground service before a watch window and
/// stop it afterwards. Each departure gets its own short window (departure
/// -45 min to +90 min), so two departures spread across a day do not keep the
/// service alive all day. Exact alarms are used when permitted.
/// </summary>
public sealed class AndroidWatchScheduler : IWatchScheduler
{
    public const string ExtraWatchId = "watchId";
    public const string ExtraAction = "action";
    public const string ActionStart = "start";
    public const string ActionStop = "stop";

    /// <summary>How long before a departure the watcher wakes up.</summary>
    private const int StartLeadMinutes = 45;

    /// <summary>How long after a departure the watcher keeps running.</summary>
    private const int StopLagMinutes = 90;

    private readonly IWatchRepository _watches;
    private readonly ILogger<AndroidWatchScheduler> _logger;

    public AndroidWatchScheduler(
        IWatchRepository watches, ILogger<AndroidWatchScheduler> logger)
    {
        _watches = watches;
        _logger = logger;
    }

    public async Task RescheduleAllAsync(CancellationToken cancellationToken = default)
    {
        var watches = await _watches.GetAllAsync(cancellationToken);
        foreach (var watch in watches)
        {
            Cancel(watch.Id);
            if (watch.Enabled)
            {
                ScheduleWatch(watch, DateTimeOffset.Now, allowImmediateStart: true);
            }
        }
    }

    public async Task ScheduleNextAsync(Guid watchId, CancellationToken cancellationToken = default)
    {
        var watch = await _watches.GetAsync(watchId, cancellationToken);
        if (watch is null || !watch.Enabled)
        {
            Cancel(watchId);
            return;
        }

        Cancel(watch.Id);
        ScheduleWatch(watch, DateTimeOffset.Now, allowImmediateStart: true);
    }

    public void Cancel(Guid watchId)
    {
        var context = Platform.AppContext;
        var alarm = (AlarmManager?)context.GetSystemService(Context.AlarmService);
        if (alarm is null)
        {
            return;
        }

        // Cancels the legacy pair plus up to 32 departure pairs.
        for (var index = 0; index < 32; index++)
        {
            alarm.Cancel(BuildPendingIntent(context, watchId, ActionStart, index));
            alarm.Cancel(BuildPendingIntent(context, watchId, ActionStop, index));
        }
    }

    private void ScheduleWatch(WatchRule watch, DateTimeOffset now, bool allowImmediateStart)
    {
        if (watch.DepartureMinutes.Count == 0)
        {
            ScheduleLegacyWindow(watch, now, 0, allowImmediateStart);
            return;
        }

        var index = 0;
        foreach (var departure in watch.DepartureMinutes.Distinct().Order())
        {
            ScheduleDeparture(watch, now, departure, index++, allowImmediateStart);
        }
    }

    private void ScheduleLegacyWindow(
        WatchRule watch, DateTimeOffset now, int index, bool allowImmediateStart)
    {
        var localNow = now.ToLocalTime();
        var startToday = localNow.Date.AddMinutes(watch.WindowStartMinutes);
        var endToday = localNow.Date.AddMinutes(watch.WindowEndMinutes);

        if (allowImmediateStart &&
            localNow.DateTime >= startToday && localNow.DateTime < endToday)
        {
            Set(watch.Id, ActionStart, now.AddSeconds(10), index);
            Set(watch.Id, ActionStop, ToOffset(endToday), index);
            return;
        }

        for (var offset = 0; offset <= 8; offset++)
        {
            var date = localNow.Date.AddDays(offset);
            if (!RunsOn(watch.Days, date.DayOfWeek))
            {
                continue;
            }

            var start = date.AddMinutes(watch.WindowStartMinutes);
            if (start <= localNow.DateTime.AddSeconds(30))
            {
                continue;
            }

            Set(watch.Id, ActionStart, ToOffset(start), index);
            Set(watch.Id, ActionStop, ToOffset(date.AddMinutes(watch.WindowEndMinutes)), index);
            return;
        }
    }

    private void ScheduleDeparture(
        WatchRule watch, DateTimeOffset now, int departure, int index, bool allowImmediateStart)
    {
        var localNow = now.ToLocalTime();

        // Already inside this departure's window: start immediately.
        var windowStart = localNow.Date.AddMinutes(departure - StartLeadMinutes);
        var windowEnd = localNow.Date.AddMinutes(departure + StopLagMinutes);

        if (allowImmediateStart &&
            localNow.DateTime >= windowStart && localNow.DateTime < windowEnd)
        {
            Set(watch.Id, ActionStart, now.AddSeconds(10), index);
            Set(watch.Id, ActionStop, ToOffset(windowEnd), index);
            return;
        }

        for (var offset = 0; offset <= 8; offset++)
        {
            var date = localNow.Date.AddDays(offset);
            if (!RunsOn(watch.Days, date.DayOfWeek))
            {
                continue;
            }

            var start = date.AddMinutes(departure - StartLeadMinutes);
            if (start <= localNow.DateTime.AddSeconds(30))
            {
                continue;
            }

            Set(watch.Id, ActionStart, ToOffset(start), index);
            Set(watch.Id, ActionStop, ToOffset(date.AddMinutes(departure + StopLagMinutes)), index);
            _logger.LogInformation(
                "Watch {Name}: departure {Departure:00}:{Minute:00} -> {Start}..{Stop}",
                watch.Name, departure / 60, departure % 60, start, date.AddMinutes(departure + StopLagMinutes));
            return;
        }
    }

    private static DateTimeOffset ToOffset(DateTime local) =>
        new(DateTime.SpecifyKind(local, DateTimeKind.Local));

    private static bool RunsOn(WeekdayFlags days, DayOfWeek day) => day switch
    {
        DayOfWeek.Monday => days.HasFlag(WeekdayFlags.Monday),
        DayOfWeek.Tuesday => days.HasFlag(WeekdayFlags.Tuesday),
        DayOfWeek.Wednesday => days.HasFlag(WeekdayFlags.Wednesday),
        DayOfWeek.Thursday => days.HasFlag(WeekdayFlags.Thursday),
        DayOfWeek.Friday => days.HasFlag(WeekdayFlags.Friday),
        DayOfWeek.Saturday => days.HasFlag(WeekdayFlags.Saturday),
        _ => days.HasFlag(WeekdayFlags.Sunday),
    };

    private void Set(Guid watchId, string action, DateTimeOffset when, int index)
    {
        var context = Platform.AppContext;
        var alarm = (AlarmManager?)context.GetSystemService(Context.AlarmService);
        if (alarm is null)
        {
            return;
        }

        var pending = BuildPendingIntent(context, watchId, action, index);
        var millis = when.ToUnixTimeMilliseconds();

        if (OperatingSystem.IsAndroidVersionAtLeast(31) && !alarm.CanScheduleExactAlarms())
        {
            alarm.SetAndAllowWhileIdle(AlarmType.RtcWakeup, millis, pending);
        }
        else
        {
            alarm.SetExactAndAllowWhileIdle(AlarmType.RtcWakeup, millis, pending);
        }
    }

    private static PendingIntent BuildPendingIntent(
        Context context, Guid watchId, string action, int index)
    {
        var intent = new Intent(context, typeof(WatchAlarmReceiver));
        intent.PutExtra(ExtraWatchId, watchId.ToString());
        intent.PutExtra(ExtraAction, action);

        return PendingIntent.GetBroadcast(
            context,
            RequestCode(watchId, action, index),
            intent,
            PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable)!;
    }

    private static int RequestCode(Guid watchId, string action, int index) =>
        (watchId.GetHashCode() & 0x003F_FFFF) * 64 + index * 2 + (action == ActionStart ? 0 : 1);

    /// <summary>Called by the alarm receiver when a window boundary is reached.</summary>
    public async Task HandleAlarmAsync(Guid watchId, string action)
    {
        var context = Platform.AppContext;

        if (action == ActionStart)
        {
            try
            {
                var service = new Intent(context, typeof(BusWatchForegroundService));
                service.SetAction(BusWatchForegroundService.ActionStart);
                if (OperatingSystem.IsAndroidVersionAtLeast(26))
                {
                    AndroidX.Core.Content.ContextCompat.StartForegroundService(context, service);
                }
                else
                {
                    context.StartService(service);
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Alarm start could not launch the service");
            }

            await RescheduleAfterAlarmAsync(watchId);
            return;
        }

        // Another watch (or the same watch's next departure) may still be
        // inside its window; only stop when nothing is active.
        var watches = await _watches.GetAllAsync();
        if (!watches.Any(w => w.Enabled && w.IsActiveOn(DateTimeOffset.Now)))
        {
            context.StopService(new Intent(context, typeof(BusWatchForegroundService)));
        }

        await RescheduleAfterAlarmAsync(watchId);
    }

    private async Task RescheduleAfterAlarmAsync(Guid watchId)
    {
        var watch = await _watches.GetAsync(watchId);
        if (watch is null || !watch.Enabled)
        {
            Cancel(watchId);
            return;
        }

        Cancel(watch.Id);
        ScheduleWatch(watch, DateTimeOffset.Now, allowImmediateStart: false);
    }
}
