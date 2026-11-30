namespace BusPing.Services.Interfaces;

/// <summary>
/// Reports and requests exemption from Android battery optimisation, which is
/// the difference between "alerts usually arrive" and "alerts arrive when the
/// OEM feels like it".
/// </summary>
public interface IBatteryOptimizationService
{
    bool IsExempt { get; }

    /// <summary>Opens the system dialog that whitelists BusPing.</summary>
    void RequestExemption();

    /// <summary>Opens the app's system settings page as a fallback.</summary>
    void OpenAppSettings();
}
