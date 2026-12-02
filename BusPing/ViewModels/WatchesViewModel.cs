using System.Collections.ObjectModel;
using BusPing.Models;
using BusPing.Services;
using BusPing.Services.Interfaces;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BusPing.ViewModels;

public sealed partial class WatchesViewModel : BaseViewModel
{
    private readonly IWatchRepository _repository;
    private readonly ISettingsService _settings;
    private readonly IWatchScheduler _scheduler;
    private readonly IGtfsService _gtfs;

    public WatchesViewModel(
        IWatchRepository repository,
        ISettingsService settings,
        IWatchScheduler scheduler,
        IGtfsService gtfs)
    {
        _repository = repository;
        _settings = settings;
        _scheduler = scheduler;
        _gtfs = gtfs;
        Title = "Watches";
    }

    public string Title { get; }

    [ObservableProperty]
    private bool _isEmpty = true;

    public ObservableCollection<WatchCardViewModel> Watches { get; } = [];

    public async Task InitializeAsync() => await LoadAsync();

    [RelayCommand]
    private async Task LoadAsync()
    {
        IsBusy = true;
        try
        {
            var rules = await _repository.GetAllAsync();
            var data = await _gtfs.LoadAsync();

            Watches.Clear();
            foreach (var rule in rules.OrderBy(r => r.RouteShortName).ThenBy(r => r.WindowStartMinutes))
            {
                Watches.Add(new WatchCardViewModel(rule, OriginFor(rule, data)));
            }

            IsEmpty = Watches.Count == 0;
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

    private static string? OriginFor(WatchRule rule, GtfsData data)
    {
        if (!string.IsNullOrWhiteSpace(rule.OriginStopName))
        {
            return rule.OriginStopName;
        }

        var trip = data.Trips.Values.FirstOrDefault(t =>
            t.RouteId == rule.RouteId && t.DirectionId == rule.DirectionId);
        var first = trip is null ? null : data.StopTimes(trip.Id).FirstOrDefault();
        return first is null ? null : data.FindStop(first.StopId)?.Name;
    }

    [RelayCommand]
    private async Task ToggleAsync(WatchCardViewModel? card)
    {
        if (card is null)
        {
            return;
        }

        card.Watch.Enabled = !card.Watch.Enabled;
        await _repository.UpsertAsync(card.Watch);
        await _scheduler.RescheduleAllAsync();
        await LoadAsync();
    }

    [RelayCommand]
    private async Task DeleteAsync(WatchCardViewModel? card)
    {
        if (card is null)
        {
            return;
        }

        if (_settings.Current.ConfirmBeforeDelete && Shell.Current is { } shell)
        {
            var confirmed = await shell.DisplayAlertAsync(
                "Delete watch?",
                $"Remove \"{card.Name}\"? This cannot be undone.",
                "Delete",
                "Cancel");

            if (!confirmed)
            {
                return;
            }
        }

        await _repository.DeleteAsync(card.Watch.Id);
        _scheduler.Cancel(card.Watch.Id);
        await _scheduler.RescheduleAllAsync();
        await LoadAsync();
    }

    [RelayCommand]
    private static Task AddAsync() => Shell.Current.GoToAsync(nameof(Views.WatchEditorPage));

    [RelayCommand]
    private static Task EditAsync(WatchCardViewModel? card) =>
        card is null
            ? Task.CompletedTask
            : Shell.Current.GoToAsync($"{nameof(Views.WatchEditorPage)}?watchId={card.Watch.Id}");
}
