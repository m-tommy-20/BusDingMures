using System.Collections.ObjectModel;
using BusPing.Models;
using BusPing.Services;
using BusPing.Services.Interfaces;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BusPing.ViewModels;

public sealed partial class DashboardViewModel : BaseViewModel
{
    private readonly IGtfsService _gtfs;
    private readonly ILiveVehicleService _live;
    private readonly IWatchRepository _watches;
    private readonly IWatchHost _host;
    private readonly IWatchScheduleSynchronizer _scheduleSync;
    private readonly IWatchScheduler _scheduler;
    private readonly IBatteryOptimizationService _battery;
    private readonly IAlertEngine _engine;
    private readonly ISettingsService _settings;
    private List<WatchRule> _rules = [];

    public DashboardViewModel(
        IGtfsService gtfs,
        ILiveVehicleService live,
        IWatchRepository watches,
        IWatchHost host,
        IWatchScheduleSynchronizer scheduleSync,
        IWatchScheduler scheduler,
        IBatteryOptimizationService battery,
        IAlertEngine engine,
        ISettingsService settings)
    {
        _gtfs = gtfs;
        _live = live;
        _watches = watches;
        _host = host;
        _scheduleSync = scheduleSync;
        _scheduler = scheduler;
        _battery = battery;
        _engine = engine;
        _settings = settings;
        Title = "Dashboard";
        _isWatching = host.IsRunning;
        _engine.EvaluationsUpdated += OnEvaluationsUpdated;
        _settings.Changed += OnSettingsChanged;
    }

    private void OnSettingsChanged(object? sender, EventArgs e) =>
        MainThread.BeginInvokeOnMainThread(RebuildCards);

    public string Title { get; }

    [ObservableProperty]
    private string _scheduleStatus = "Schedule not loaded";

    [ObservableProperty]
    private string _liveStatus = "Live data not loaded";

    [ObservableProperty]
    private int _vehicleCount;

    [ObservableProperty]
    private int _activeWatchCount;

    [ObservableProperty]
    private bool _isEmpty = true;

    [ObservableProperty]
    private bool _isWatching;

    [ObservableProperty]
    private bool _isRefreshing;

    [ObservableProperty]
    private bool _showBatteryWarning;

    [ObservableProperty]
    private string _batteryWarningText =
        "Battery optimisation is on — alerts may be delayed. Open Settings → Battery guidance.";

    public bool IsNotWatching => !IsWatching;

    public string WatchingText => IsWatching
        ? "Background watching is on. Alerts arrive even when the app is closed."
        : "Background watching is off. Start it to receive alerts on your phone.";

    partial void OnIsWatchingChanged(bool value)
    {
        OnPropertyChanged(nameof(WatchingText));
        OnPropertyChanged(nameof(IsNotWatching));
    }

    public ObservableCollection<DashboardWatchCard> Watches { get; } = [];

    private void OnEvaluationsUpdated(object? sender, EventArgs e) =>
        MainThread.BeginInvokeOnMainThread(() =>
        {
            IsWatching = _host.IsRunning;
            RebuildCards();
        });

    private void RebuildCards()
    {
        var now = DateTimeOffset.Now;
        var running = _host.IsRunning;

        Watches.Clear();
        foreach (var rule in _rules
                     .Where(r => r.Enabled)
                     .OrderBy(r => NextDepartureAt(r, now) ?? DateTimeOffset.MaxValue)
                     .ThenBy(r => r.RouteShortName, RouteNumberComparer.Instance))
        {
            Watches.Add(new DashboardWatchCard(
                rule,
                OriginFor(rule),
                _engine.Evaluations.GetValueOrDefault(rule.Id),
                running,
                now,
                _settings.Current.DeveloperModeUnlocked));
        }
    }

    /// <summary>Next departure as an instant, used to sort the dashboard.</summary>
    private static DateTimeOffset? NextDepartureAt(WatchRule watch, DateTimeOffset now)
    {
        if (watch.DepartureMinutes.Count == 0)
        {
            return null;
        }

        var local = now.ToLocalTime();

        for (var offset = 0; offset <= 7; offset++)
        {
            var date = local.Date.AddDays(offset);
            if (!RunsOn(watch.Days, date.DayOfWeek))
            {
                continue;
            }

            foreach (var departure in watch.DepartureMinutes.Order())
            {
                var candidate = new DateTimeOffset(
                    DateTime.SpecifyKind(date.AddMinutes(departure), DateTimeKind.Local));

                if (candidate >= local)
                {
                    return candidate;
                }
            }
        }

        return null;
    }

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

    /// <summary>First stop of the direction, falling back to the saved value.</summary>
    private string? OriginFor(WatchRule watch)
    {
        if (!string.IsNullOrWhiteSpace(watch.OriginStopName))
        {
            return watch.OriginStopName;
        }

        var data = _gtfs.Current;
        if (data is null)
        {
            return null;
        }

        var trip = data.Trips.Values.FirstOrDefault(t =>
            t.RouteId == watch.RouteId && t.DirectionId == watch.DirectionId);
        var first = trip is null ? null : data.StopTimes(trip.Id).FirstOrDefault();
        return first is null ? null : data.FindStop(first.StopId)?.Name;
    }

    public async Task InitializeAsync()
    {
        await LoadScheduleAsync();
        var snapped = await _scheduleSync.SnapToCurrentScheduleAsync();
        if (snapped > 0)
        {
            StatusMessage = $"Updated {snapped} watch schedule(s) to the current timetable.";
        }

        await RefreshAsync();
        await _scheduler.RescheduleAllAsync();
        ShowBatteryWarning = !_battery.IsExempt;
    }

    [RelayCommand]
    private async Task RefreshAsync()
    {
        if (IsBusy)
        {
            return;
        }

        IsBusy = true;
        IsRefreshing = true;
        HasError = false;

        try
        {
            var rules = await _watches.GetAllAsync();
            _rules = rules.ToList();
            RebuildCards();

            ActiveWatchCount = rules.Count(r => r.Enabled);
            IsEmpty = rules.Count == 0;
            IsWatching = _host.IsRunning;

            var vehicles = await _live.GetVehiclesAsync();
            VehicleCount = vehicles.Count;
            LiveStatus = _live.IsStale
                ? $"Live data unavailable — showing {vehicles.Count} cached vehicles"
                : $"Live: {vehicles.Count} vehicles seen {_live.LastUpdated:HH:mm:ss}";

            HasError = _live.LastError is not null;
        }
        catch (Exception ex)
        {
            HasError = true;
            StatusMessage = ex.Message;
        }
        finally
        {
            IsBusy = false;
            IsRefreshing = false;
        }
    }

    [RelayCommand]
    private async Task StartWatchingAsync()
    {
        try
        {
            await _host.StartAsync();

            // The service starts asynchronously; give Android a moment before
            // deciding whether the start failed.
            for (var attempt = 0; attempt < 25 && !_host.IsRunning; attempt++)
            {
                await Task.Delay(100);
            }

            IsWatching = _host.IsRunning;
            RebuildCards();
            StatusMessage = IsWatching
                ? "Watching in the background."
                : "Android did not start the watcher. Check notification permissions.";
            HasError = !IsWatching;
        }
        catch (Exception ex)
        {
            HasError = true;
            StatusMessage = ex.Message;
        }
    }

    [RelayCommand]
    private async Task StopWatchingAsync()
    {
        await _host.StopAsync();

        for (var attempt = 0; attempt < 25 && _host.IsRunning; attempt++)
        {
            await Task.Delay(100);
        }

        IsWatching = _host.IsRunning;
        RebuildCards();
        StatusMessage = "Background watching stopped.";
        HasError = false;
    }

    private async Task LoadScheduleAsync()
    {
        try
        {
            ScheduleStatus = "Loading schedule…";
            var data = await _gtfs.LoadAsync();
            ScheduleStatus = $"Schedule: {data.Routes.Count} lines · {data.Stops.Count} stops";
        }
        catch (Exception ex)
        {
            ScheduleStatus = "Schedule unavailable";
            HasError = true;
            StatusMessage = ex.Message;
        }
    }
}
