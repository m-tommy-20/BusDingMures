using Android.Content;
using Android.OS;
using Android.Provider;
using BusPing.Services.Interfaces;
using Microsoft.Extensions.Logging;

namespace BusPing.Services.Android;

public sealed class AndroidBatteryOptimizationService : IBatteryOptimizationService
{
    private readonly ILogger<AndroidBatteryOptimizationService> _logger;

    public AndroidBatteryOptimizationService(ILogger<AndroidBatteryOptimizationService> logger)
    {
        _logger = logger;
    }

    public bool IsExempt
    {
        get
        {
            try
            {
                var context = Platform.AppContext;
                var power = (PowerManager?)context.GetSystemService(Context.PowerService);
                return power?.IsIgnoringBatteryOptimizations(context.PackageName!) ?? false;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Could not read battery optimisation state");
                return false;
            }
        }
    }

    public void RequestExemption()
    {
        var context = Platform.AppContext;

        try
        {
            var intent = new Intent(Settings.ActionRequestIgnoreBatteryOptimizations);
            intent.SetData(global::Android.Net.Uri.Parse($"package:{context.PackageName}"));
            intent.AddFlags(ActivityFlags.NewTask);
            context.StartActivity(intent);
        }
        catch (Exception ex)
        {
            // Some OEM builds do not expose the direct request; fall back to the
            // general list so the user can still find the app.
            _logger.LogWarning(ex, "Direct exemption request unavailable");
            try
            {
                var fallback = new Intent(Settings.ActionIgnoreBatteryOptimizationSettings);
                fallback.AddFlags(ActivityFlags.NewTask);
                context.StartActivity(fallback);
            }
            catch (Exception fallbackEx)
            {
                _logger.LogWarning(fallbackEx, "Battery optimisation settings unavailable");
                OpenAppSettings();
            }
        }
    }

    public void OpenAppSettings()
    {
        try
        {
            var context = Platform.AppContext;
            var intent = new Intent(Settings.ActionApplicationDetailsSettings);
            intent.SetData(global::Android.Net.Uri.Parse($"package:{context.PackageName}"));
            intent.AddFlags(ActivityFlags.NewTask);
            context.StartActivity(intent);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "App settings could not be opened");
        }
    }
}
