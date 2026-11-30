using BusPing.Services.Interfaces;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BusPing.ViewModels;

public sealed partial class BatteryHelpViewModel : BaseViewModel
{
    private readonly IBatteryOptimizationService _battery;

    public BatteryHelpViewModel(IBatteryOptimizationService battery)
    {
        _battery = battery;
        Title = "Battery guidance";
        _isExempt = battery.IsExempt;
    }

    public string Title { get; }

    [ObservableProperty]
    private bool _isExempt;

    public string StatusTitle => IsExempt
        ? "BusPing can run in the background"
        : "Battery optimisation may delay alerts";

    public string StatusDetail => IsExempt
        ? "Android will not stop BusPing while it is watching. Keep the ongoing notification enabled."
        : "Android may pause or kill background apps to save power. Allow BusPing to run without restrictions, otherwise alerts can arrive late or not at all.";

    partial void OnIsExemptChanged(bool value)
    {
        OnPropertyChanged(nameof(StatusTitle));
        OnPropertyChanged(nameof(StatusDetail));
    }

    public void RefreshStatus() => IsExempt = _battery.IsExempt;

    [RelayCommand]
    private void RequestExemption() => _battery.RequestExemption();

    [RelayCommand]
    private void OpenSettings() => _battery.OpenAppSettings();

    [RelayCommand]
    private void CheckAgain() => RefreshStatus();
}
