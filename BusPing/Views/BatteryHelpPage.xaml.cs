using BusPing.ViewModels;

namespace BusPing.Views;

public partial class BatteryHelpPage : ContentPage
{
    private readonly BatteryHelpViewModel _viewModel;

    public BatteryHelpPage(BatteryHelpViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = _viewModel = viewModel;
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        // The user may have changed the system setting while this page was open.
        _viewModel.RefreshStatus();
    }
}
