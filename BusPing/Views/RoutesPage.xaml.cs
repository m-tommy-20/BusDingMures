using System.ComponentModel;
using BusPing.ViewModels;

namespace BusPing.Views;

public partial class RoutesPage : ContentPage
{
    private readonly RoutesViewModel _viewModel;
    private readonly IDispatcherTimer _locationsTimer;

    public RoutesPage(RoutesViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = _viewModel = viewModel;
        _viewModel.PropertyChanged += OnViewModelPropertyChanged;

        _locationsTimer = Dispatcher.CreateTimer();
        _locationsTimer.Interval = TimeSpan.FromSeconds(30);
        _locationsTimer.Tick += (_, _) =>
        {
            if (_viewModel.RefreshLocationsCommand.CanExecute(null))
            {
                _viewModel.RefreshLocationsCommand.Execute(null);
            }
        };
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await _viewModel.InitializeAsync();
        _locationsTimer.Start();
    }

    protected override void OnDisappearing()
    {
        _locationsTimer.Stop();
        base.OnDisappearing();
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(RoutesViewModel.SelectedRoute))
        {
            // Selecting a line should reveal the page, not keep the keyboard up.
            RouteSearch.Unfocus();
        }
        else if (e.PropertyName == nameof(RoutesViewModel.SelectedDeparture) &&
                 _viewModel.SelectedDeparture is { } departure)
        {
            Dispatcher.Dispatch(() =>
                DeparturesView.ScrollTo(departure, position: ScrollToPosition.Center, animate: false));
        }
    }
}
