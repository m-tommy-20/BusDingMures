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
}
