using System.Collections.ObjectModel;
using BusPing.Models;
using BusPing.Services;
using BusPing.Services.Interfaces;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BusPing.ViewModels;

public sealed partial class RoutesViewModel : BaseViewModel
{
    private readonly IGtfsService _gtfs;
    private readonly ILiveVehicleService _live;
    private readonly SemaphoreSlim _locationsGate = new(1, 1);
    private GtfsData? _data;
    private List<RouteItemViewModel> _allRoutes = [];
    private string _originName = string.Empty;

    public RoutesViewModel(IGtfsService gtfs, ILiveVehicleService live)
    {
        _gtfs = gtfs;
        _live = live;
        Title = "Routes";
    }

    public string Title { get; }

    [ObservableProperty]
    private string _searchText = string.Empty;

    [ObservableProperty]
    private RouteItemViewModel? _selectedRoute;

    [ObservableProperty]
    private DirectionOption? _selectedDirection;

    [ObservableProperty]
    private RouteDepartureItem? _selectedDeparture;

    [ObservableProperty]
    private string _timelineSummary = "Choose a line to see its stops";

    [ObservableProperty]
    private string _departuresDayText = string.Empty;

    [ObservableProperty]
    private double _routesListHeight = 64;

    public ObservableCollection<RouteItemViewModel> Routes { get; } = [];
    public ObservableCollection<DirectionOption> Directions { get; } = [];
    public ObservableCollection<RouteDepartureItem> Departures { get; } = [];
    public ObservableCollection<TimelineStopViewModel> Timeline { get; } = [];
    public ObservableCollection<CurrentLocationItem> CurrentLocations { get; } = [];

    public bool HasLocations => CurrentLocations.Count > 0;
    public bool HasNoLocations => !HasLocations;

    public async Task InitializeAsync()
    {
        if (_data is not null)
        {
            await RefreshLocationsAsync();
            return;
        }

        IsBusy = true;
        try
        {
            _data = await _gtfs.LoadAsync();
            _allRoutes = _data.Routes.Values
                .Select(route => new RouteItemViewModel(
                    route,
                    _data.Trips.Values.Count(t => t.RouteId == route.Id),
                    _data.Trips.Values
                        .Where(t => t.RouteId == route.Id)
                        .SelectMany(t => _data.StopTimes(t.Id))
                        .Select(st => st.StopId)
                        .Distinct()
                        .Count()))
                .OrderBy(r => r.Route.ShortName, StringComparer.OrdinalIgnoreCase)
                .ToList();

            ApplyFilter();
            await RefreshLocationsAsync();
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
    private async Task ReloadAsync()
    {
        _data = null;
        _allRoutes = [];
        Routes.Clear();
        Directions.Clear();
        Departures.Clear();
        Timeline.Clear();
        CurrentLocations.Clear();
        TimelineSummary = "Choose a line to see its stops";
        DeparturesDayText = string.Empty;
        await InitializeAsync();
    }

    [RelayCommand]
    private async Task RefreshLocationsAsync()
    {
        // Avoid two refreshes racing and duplicating the same buses.
        await _locationsGate.WaitAsync();
        try
        {
            CurrentLocations.Clear();

        if (_data is null || SelectedRoute is null)
        {
            OnPropertyChanged(nameof(HasLocations));
            OnPropertyChanged(nameof(HasNoLocations));
            return;
        }

        try
        {
            var vehicles = await _live.GetVehiclesAsync();
            var today = DateOnly.FromDateTime(DateTime.Now);

            foreach (var vehicle in vehicles.Where(v =>
                         RouteMatcher.Matches(
                             SelectedRoute.Route.ShortName,
                             SelectedRoute.Route.Id,
                             v.Route,
                             v.RouteId)))
            {
                var trip = vehicle.TripId is { } tripId ? _data.FindTrip(tripId) : null;
                trip ??= TripMatcher.Match(_data, vehicle, SelectedRoute.Route.Id, today)?.Trip;

                // The selector above decides the direction shown here.
                if (SelectedDirection is { } direction &&
                    !string.IsNullOrEmpty(trip?.DirectionId) &&
                    trip.DirectionId != direction.DirectionId)
                {
                    continue;
                }

                if (SelectedDirection is { } selected &&
                    trip is null &&
                    !string.IsNullOrEmpty(vehicle.DirectionId) &&
                    vehicle.DirectionId != selected.DirectionId)
                {
                    continue;
                }

                var stopName = vehicle.Schedule?.StopName;
                var atStop = false;

                if (!string.IsNullOrEmpty(stopName))
                {
                    var stop = _data.Stops.Values.FirstOrDefault(s => s.Name == stopName);
                    atStop = stop is not null && Geo.DistanceMeters(stop, vehicle) <= 150;
                }
                else if (trip is not null)
                {
                    Stop? nearest = null;
                    var best = double.MaxValue;

                    foreach (var call in _data.StopTimes(trip.Id))
                    {
                        if (_data.FindStop(call.StopId) is not { } stop)
                        {
                            continue;
                        }

                        var distance = Geo.DistanceMeters(stop, vehicle);
                        if (distance < best)
                        {
                            best = distance;
                            nearest = stop;
                        }
                    }

                    if (nearest is not null)
                    {
                        stopName = nearest.Name;
                        atStop = best <= 150;
                    }
                }

                if (string.IsNullOrEmpty(stopName))
                {
                    var nearest = _data.Stops.Values
                        .OrderBy(s => Geo.DistanceMeters(s, vehicle))
                        .FirstOrDefault();

                    if (nearest is not null)
                    {
                        stopName = nearest.Name;
                        atStop = Geo.DistanceMeters(nearest, vehicle) <= 150;
                    }
                }

                if (!string.IsNullOrEmpty(stopName))
                {
                    CurrentLocations.Add(new CurrentLocationItem(
                        vehicle.VehicleId,
                        atStop,
                        stopName));
                }
            }
        }
        catch (Exception ex)
        {
            StatusMessage = ex.Message;
            HasError = true;
        }
        }
        finally
        {
            OnPropertyChanged(nameof(HasLocations));
            OnPropertyChanged(nameof(HasNoLocations));
            _locationsGate.Release();
        }
    }

    partial void OnSearchTextChanged(string value) => ApplyFilter();

    partial void OnSelectedRouteChanged(RouteItemViewModel? value)
    {
        Directions.Clear();
        Departures.Clear();
        Timeline.Clear();

        if (value is null || _data is null)
        {
            return;
        }

        foreach (var group in _data.Trips.Values
                     .Where(t => t.RouteId == value.Route.Id)
                     .GroupBy(t => t.DirectionId)
                     .OrderBy(g => g.Key, StringComparer.Ordinal))
        {
            var firstTrip = group.OrderBy(t => t.Id, StringComparer.Ordinal).First();
            var firstCall = _data.StopTimes(firstTrip.Id).FirstOrDefault();
            var origin = firstCall is null ? string.Empty : _data.FindStop(firstCall.StopId)?.Name ?? string.Empty;
            var headsign = firstTrip.Headsign?.Trim() ?? string.Empty;

            var label = !string.IsNullOrEmpty(origin) && !string.IsNullOrEmpty(headsign)
                ? string.Equals(origin, headsign, StringComparison.OrdinalIgnoreCase)
                    ? headsign
                    : $"{origin} → {headsign}"
                : !string.IsNullOrEmpty(headsign)
                    ? headsign
                    : $"Direction {group.Key}";

            Directions.Add(new DirectionOption(group.Key, label, firstTrip));
        }

        SelectedDirection = Directions.FirstOrDefault();
    }

    [RelayCommand]
    private void SelectDeparture(RouteDepartureItem? departure)
    {
        if (departure is not null)
        {
            SelectedDeparture = departure;
        }
    }

    partial void OnSelectedDirectionChanged(DirectionOption? value)
    {
        BuildDepartures(value);
        _ = RefreshLocationsAsync();
    }

    partial void OnSelectedDepartureChanged(RouteDepartureItem? value)
    {
        foreach (var departure in Departures)
        {
            departure.IsSelected = departure == value;
        }

        BuildTimeline(value);
    }

    private void BuildDepartures(DirectionOption? direction)
    {
        Departures.Clear();
        SelectedDeparture = null;
        DeparturesDayText = string.Empty;

        if (direction is null || _data is null || SelectedRoute is null)
        {
            TimelineSummary = "Choose a line and a direction";
            return;
        }

        var now = DateTimeOffset.Now;
        var nowMinutes = now.Hour * 60 + now.Minute;

        for (var offset = 0; offset <= 7; offset++)
        {
            var date = now.LocalDateTime.Date.AddDays(offset);
            var serviceDate = DateOnly.FromDateTime(date);

            var trips = _data.Trips.Values.Where(t =>
                t.RouteId == SelectedRoute.Route.Id &&
                t.DirectionId == direction.DirectionId &&
                _data.IsServiceRunning(t.ServiceId, serviceDate)).ToList();

            if (trips.Count == 0)
            {
                continue;
            }

            var byTime = new SortedDictionary<int, RouteDepartureItem>();

            foreach (var trip in trips)
            {
                var first = _data.StopTimes(trip.Id).FirstOrDefault();
                if (first is null)
                {
                    continue;
                }

                var minutes = first.DepartureSeconds / 60 % (24 * 60);
                byTime.TryAdd(minutes, new RouteDepartureItem(
                    minutes, $"{minutes / 60:00}:{minutes % 60:00}", trip.Id));
            }

            if (byTime.Count == 0)
            {
                continue;
            }

            // On the current day, skip if every departure has already left.
            var upcoming = offset == 0
                ? byTime.Keys.Where(m => m >= nowMinutes).ToList()
                : byTime.Keys.ToList();

            if (upcoming.Count == 0)
            {
                continue;
            }

            foreach (var option in byTime.Values)
            {
                Departures.Add(option);
            }

            _originName = _data.FindStop(
                _data.StopTimes(byTime.Values.First().TripId).First().StopId)?.Name ?? string.Empty;

            DeparturesDayText = offset switch
            {
                0 => "Today",
                1 => "Tomorrow",
                _ => date.ToString("dddd"),
            };

            SelectedDeparture = Departures.FirstOrDefault(d => d.Minutes >= nowMinutes)
                                ?? Departures.First();
            return;
        }

        DeparturesDayText = "No service in the next 7 days";
        TimelineSummary = "No scheduled departures";
    }

    private void BuildTimeline(RouteDepartureItem? departure)
    {
        Timeline.Clear();

        if (departure is null || _data is null)
        {
            TimelineSummary = "Choose a departure";
            return;
        }

        var calls = _data.StopTimes(departure.TripId);
        foreach (var call in calls)
        {
            if (_data.FindStop(call.StopId) is { } stop)
            {
                Timeline.Add(new TimelineStopViewModel(call, stop));
            }
        }

        var first = calls.FirstOrDefault();
        var last = calls.LastOrDefault();
        TimelineSummary = first is null || last is null
            ? "No scheduled stops for this departure"
            : $"Departure {first.Departure.Hours:00}:{first.Departure.Minutes:00} " +
              $"from {_originName} · {calls.Count} stops · " +
              $"arrives {last.Arrival.Hours:00}:{last.Arrival.Minutes:00}";
    }

    private void ApplyFilter()
    {
        var query = SearchText.Trim();
        var filtered = string.IsNullOrEmpty(query)
            ? _allRoutes
            : _allRoutes
                .Where(r => r.Route.ShortName.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                            r.Route.LongName.Contains(query, StringComparison.OrdinalIgnoreCase))
                .ToList();

        Routes.Clear();
        foreach (var route in filtered)
        {
            Routes.Add(route);
        }

        RoutesListHeight = Math.Clamp(filtered.Count * 62, 62, 200);
    }
}
