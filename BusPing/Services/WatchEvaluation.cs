namespace BusPing.Services;

public enum WatchEvaluationState
{
    /// <summary>The watch is not inside its days/time window right now.</summary>
    OutsideWindow,

    /// <summary>Window is active but no matching vehicle is in the feed.</summary>
    WaitingForVehicle,

    /// <summary>A vehicle is running the passenger's own trip.</summary>
    OnTrip,

    /// <summary>A vehicle is inbound to the terminus where the passenger boards.</summary>
    Incoming,
}

/// <summary>
/// A read-only view of what the alert engine currently sees for one watch.
/// Used by the dashboard; it is rebuilt after every evaluation tick.
/// </summary>
public sealed record WatchEvaluation(
    Guid WatchRuleId,
    WatchEvaluationState State,
    string? VehicleId,
    string? Headsign,
    string? NextStopName,
    double? EtaMinutes,
    int? StopsAway,
    bool IsExactTrip,
    DateTimeOffset UpdatedAt);
