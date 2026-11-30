using Android.App;
using Android.Content;
using BusPing.Models;
using BusPing.Services.Interfaces;
using Microsoft.Extensions.Logging;

namespace BusPing.Services.Android;

/// <summary>
/// Uses AlarmManager to start the foreground service before a watch window and
/// stop it afterwards. Exact alarms are used when the user granted
/// "Alarms &amp; reminders"; otherwise the OS may delay the start by minutes.
/// </summary>
public sealed class AndroidWatchScheduler : IWatchScheduler
{
    public const string ExtraWatchId = "watchId";
    public const string ExtraAction = "action";
    public const string ActionStart = "start";
    public const string ActionStop = "stop";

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
            if (!watch.Enabled)
            {
                continue;
            }

            Schedule(watch, DateTimeOffset.Now);
        }
    }

    public async Task ScheduleNextAsync(Guid watchId, CancellationToken cancellationToken = default)
    {
        var watch = await _watches.GetAsync(watchId, cancellationToken);
        if (watch is null || !watch.Enabled)
        {
            return;
        }

        Cancel(watch.Id);
        Schedule(watch, DateTimeOffset.Now.AddMinutes(1));
    }

    public void Cancel(Guid watchId)
    {
        var context = Platform.AppContext;
        var alarm = (AlarmManager?)context.GetSystemService(Context.AlarmService);
        if (alarm is null)
        {
            return;
        }

        alarm.Cancel(BuildPendingIntent(context, watchId, ActionStart));
        alarm.Cancel(BuildPendingIntent(context, watchId, ActionStop));
    }

    private void Schedule(WatchRule watch, DateTimeOffset now)
    {
        if (!TryNextStart(watch, now, out var start))
        {
            return;
        }

        var minutes = Math.Max(15, watch.WindowEndMinutes - watch.WindowStartMinutes);
        var stop = start.AddMinutes(minutes);

        Set(watch.Id, ActionStart, start);
        Set(watch.Id, ActionStop, stop);

        _logger.LogInformation(
            "Scheduled watch {Name}: start {Start}, stop {Stop}", watch.Name, start, stop);

        // Android caps the number of pending exact alarms per app; one pair per
        // watch is well within the limit.
    }

    private void Set(Guid watchId, string action, DateTimeOffset when)
    {
        var context = Platform.AppContext;
        var alarm = (AlarmManager?)context.GetSystemService(Context.AlarmService);
        if (alarm is null)
        {
            return;
        }

        var pending = BuildPendingIntent(context, watchId, action);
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

    private static PendingIntent BuildPendingIntent(Context context, Guid watchId, string action)
    {
        var intent = new Intent(context, typeof(WatchAlarmReceiver));
        intent.PutExtra(ExtraWatchId, watchId.ToString());
        intent.PutExtra(ExtraAction, action);

        return PendingIntent.GetBroadcast(
            context,
            RequestCode(watchId, action),
            intent,
            PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable)!;
    }

    private static int RequestCode(Guid watchId, string action) =>
        (watchId.GetHashCode() & 0x3FFF_FFFF) * 2 + (action == ActionStart ? 0 : 1);

    /// <summary>Next start at or after <paramref name="after"/>, within 8 days.</summary>
    private static bool TryNextStart(
        WatchRule watch, DateTimeOffset after, out DateTimeOffset start)
    {
        var local = after.ToLocalTime();

        for (var offset = 0; offset <= 8; offset++)
        {
            var date = local.Date.AddDays(offset);
            var flag = date.DayOfWeek switch
            {
                DayOfWeek.Monday => WeekdayFlags.Monday,
                DayOfWeek.Tuesday => WeekdayFlags.Tuesday,
                DayOfWeek.Wednesday => WeekdayFlags.Wednesday,
                DayOfWeek.Thursday => WeekdayFlags.Thursday,
                DayOfWeek.Friday => WeekdayFlags.Friday,
                DayOfWeek.Saturday => WeekdayFlags.Saturday,
                _ => WeekdayFlags.Sunday,
            };

            if (!watch.Days.HasFlag(flag))
            {
                continue;
            }

            var candidate = new DateTimeOffset(
                DateTime.SpecifyKind(
                    date.AddMinutes(watch.WindowStartMinutes), DateTimeKind.Local));

            if (candidate > after.AddSeconds(30))
            {
                start = candidate;
                return true;
            }
        }

        start = default;
        return false;
    }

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

            await ScheduleNextAsync(watchId);
            return;
        }

        context.StopService(new Intent(context, typeof(BusWatchForegroundService)));
        await ScheduleNextAsync(watchId);
    }
}
