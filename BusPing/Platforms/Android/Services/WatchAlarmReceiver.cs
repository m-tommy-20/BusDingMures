using Android.Content;
using BusPing.Services.Interfaces;
using Microsoft.Extensions.DependencyInjection;

namespace BusPing.Services.Android;

/// <summary>Receives the scheduled window boundary broadcasts.</summary>
[BroadcastReceiver(Enabled = true, Exported = false)]
public sealed class WatchAlarmReceiver : BroadcastReceiver
{
    public override void OnReceive(Context? context, Intent? intent)
    {
        var idText = intent?.GetStringExtra(AndroidWatchScheduler.ExtraWatchId);
        var action = intent?.GetStringExtra(AndroidWatchScheduler.ExtraAction);
        if (!Guid.TryParse(idText, out var watchId) || string.IsNullOrEmpty(action))
        {
            return;
        }

        var services = IPlatformApplication.Current?.Services;
        if (services?.GetService<IWatchScheduler>() is AndroidWatchScheduler scheduler)
        {
            _ = scheduler.HandleAlarmAsync(watchId, action);
        }
    }
}

/// <summary>
/// Rebuilds the alarms after a reboot, app update or clock/timezone change.
/// Without this, Android would drop every scheduled window.
/// </summary>
[BroadcastReceiver(Enabled = true, Exported = true)]
[global::Android.App.IntentFilter(
    new[]
    {
        Intent.ActionBootCompleted,
        Intent.ActionMyPackageReplaced,
        Intent.ActionTimezoneChanged,
        Intent.ActionTimeChanged,
    })]
public sealed class BootReceiver : BroadcastReceiver
{
    public override void OnReceive(Context? context, Intent? intent)
    {
        var services = IPlatformApplication.Current?.Services;
        if (services?.GetService<IWatchScheduler>() is { } scheduler)
        {
            _ = scheduler.RescheduleAllAsync();
        }
    }
}
