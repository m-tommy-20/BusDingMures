using BusPing.Models;
using BusPing.Services.Interfaces;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.DependencyInjection;

namespace BusPing.ViewModels;

public sealed partial class SettingsViewModel : BaseViewModel
{
    private readonly ISettingsService _settings;
    private readonly IGtfsService _gtfs;
    private readonly IWatchScheduleSynchronizer _scheduleSync;
    private readonly IBatteryOptimizationService _battery;
    private readonly IServiceProvider _services;
    private readonly IWatchHost _host;

    public SettingsViewModel(
        ISettingsService settings,
        IGtfsService gtfs,
        IWatchScheduleSynchronizer scheduleSync,
        IBatteryOptimizationService battery,
        IServiceProvider services,
        IWatchHost host)
    {
        _settings = settings;
        _gtfs = gtfs;
        _scheduleSync = scheduleSync;
        _battery = battery;
        _services = services;
        _host = host;
        _isWatching = host.IsRunning;
        _isBatteryExempt = battery.IsExempt;
        _devModeUnlocked = Preferences.Get("dev.unlocked", false);

        var current = settings.Current;
        _themeIndex = (int)current.Theme;
        _pollSeconds = current.PollSeconds;
        _defaultLeadMinutes = current.DefaultLeadMinutes;
        _soundEnabled = current.SoundEnabled;
        _confirmBeforeDelete = current.ConfirmBeforeDelete;
    }

    public string Title => "Settings";

    public string[] ThemeOptions { get; } = ["Follow system", "Light", "Dark"];

    [ObservableProperty]
    private int _themeIndex;

    private bool _themeReady;

    partial void OnThemeIndexChanged(int value)
    {
        if (value is < 0 or > 2)
        {
            return;
        }

        // Apply immediately so the change is visible before saving.
        _settings.ApplyTheme((AppThemeMode)value);

        // Persist as soon as the user picks a theme; this keeps the choice even
        // if the app is killed before Save is pressed.
        if (_themeReady)
        {
            _ = _settings.SetThemeAsync((AppThemeMode)value);
        }
    }

    /// <summary>
    /// Called when the Settings page appears; the initial picker assignment is
    /// not treated as a user change.
    /// </summary>
    public void MarkThemeReady() => _themeReady = true;

    [ObservableProperty]
    private int _pollSeconds;

    [ObservableProperty]
    private int _defaultLeadMinutes;

    [ObservableProperty]
    private bool _soundEnabled;

    [ObservableProperty]
    private bool _confirmBeforeDelete;

    [ObservableProperty]
    private string _scheduleStatus = string.Empty;

    [ObservableProperty]
    private bool _isBatteryExempt;

    [ObservableProperty]
    private bool _devModeUnlocked;

    [ObservableProperty]
    private bool _isWatching;

    private int _aboutTapCount;

    public bool IsNotWatching => !IsWatching;

    public string WatchingChipText => IsWatching ? "Watching" : "Off";
    public string WatchingTone => IsWatching ? "Success" : "Neutral";

    public string WatchingSummary => IsWatching
        ? "Watching in the background. Alerts arrive even when the app is closed."
        : "Watching is off. Normally your saved alarms start it automatically; you can start it here for testing.";

    public string DevWatchingText => IsWatching
        ? "Watcher: running (foreground service active)."
        : "Watcher: off — start it in Background watching.";

    partial void OnIsWatchingChanged(bool value)
    {
        OnPropertyChanged(nameof(IsNotWatching));
        OnPropertyChanged(nameof(WatchingChipText));
        OnPropertyChanged(nameof(WatchingTone));
        OnPropertyChanged(nameof(WatchingSummary));
        OnPropertyChanged(nameof(DevWatchingText));
    }

    public void RefreshWatchingStatus() => IsWatching = _host.IsRunning;

    [RelayCommand]
    private async Task StartWatchingAsync()
    {
        await _host.StartAsync();
        for (var attempt = 0; attempt < 25 && !_host.IsRunning; attempt++)
        {
            await Task.Delay(100);
        }

        IsWatching = _host.IsRunning;
        StatusMessage = IsWatching ? "Watching in the background." : "Android did not start the watcher.";
        HasError = !IsWatching;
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
        StatusMessage = "Watching stopped.";
        HasError = false;
    }

    /// <summary>Hides the developer section again.</summary>
    [RelayCommand]
    private void DisableDeveloperMode()
    {
        DevModeUnlocked = false;
        _aboutTapCount = 0;
        Preferences.Set("dev.unlocked", false);
    }

    /// <summary>Hidden developer access: ten taps on the About heading.</summary>
    [RelayCommand]
    private void AboutTapped()
    {
        if (DevModeUnlocked)
        {
            return;
        }

        _aboutTapCount++;
        if (_aboutTapCount < 10)
        {
            return;
        }

        DevModeUnlocked = true;
        Preferences.Set("dev.unlocked", true);
        StatusMessage = "Developer options unlocked";
        HasError = false;
    }

    [RelayCommand]
    private async Task OpenAlertHistoryAsync()
    {
        var page = _services.GetRequiredService<Views.AlertsPage>();
        await Shell.Current.Navigation.PushModalAsync(page);
    }

    public string BatterySummary => IsBatteryExempt
        ? "BusPing is exempt from battery optimisation."
        : "Battery optimisation is on — background alerts may be delayed or stopped.";

    public string BatteryChipText => IsBatteryExempt ? "Exempt" : "Optimised";
    public string BatteryTone => IsBatteryExempt ? "Success" : "Warning";

    partial void OnIsBatteryExemptChanged(bool value)
    {
        OnPropertyChanged(nameof(BatterySummary));
        OnPropertyChanged(nameof(BatteryChipText));
        OnPropertyChanged(nameof(BatteryTone));
    }

    public void RefreshBatteryStatus() => IsBatteryExempt = _battery.IsExempt;

    [RelayCommand]
    private static Task OpenBatteryHelpAsync() =>
        Shell.Current.GoToAsync(nameof(Views.BatteryHelpPage));

    [RelayCommand]
    private async Task SaveAsync()
    {
        IsBusy = true;
        try
        {
            var updated = _settings.Current.Clone();
            updated.Theme = (AppThemeMode)ThemeIndex;
            updated.PollSeconds = PollSeconds;
            updated.DefaultLeadMinutes = DefaultLeadMinutes;
            updated.SoundEnabled = SoundEnabled;
            updated.ConfirmBeforeDelete = ConfirmBeforeDelete;

            await _settings.SaveAsync(updated);
            StatusMessage = "Settings saved";
            HasError = false;
        }
        catch (Exception ex)
        {
            HasError = true;
            StatusMessage = ex.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task RefreshScheduleAsync()
    {
        IsBusy = true;
        ScheduleStatus = "Downloading schedule…";
        try
        {
            var data = await _gtfs.LoadAsync(forceRefresh: true);
            var snapped = await _scheduleSync.SnapToCurrentScheduleAsync();
            ScheduleStatus = $"Updated: {data.Routes.Count} lines · {data.Stops.Count} stops" +
                             (snapped > 0 ? $" · {snapped} watch schedule(s) re-aligned" : string.Empty);
            HasError = false;
        }
        catch (Exception ex)
        {
            ScheduleStatus = "Update failed";
            HasError = true;
            StatusMessage = ex.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private void ApplyTheme() => _settings.ApplyTheme();
}
