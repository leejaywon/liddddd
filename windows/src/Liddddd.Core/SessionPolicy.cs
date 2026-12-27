namespace Liddddd.Core;

/// <summary>Counts battery reads that failed in a row, so that one bad read does not stop a session.</summary>
public struct BatteryMonitor
{
    public const int FailureLimit = 3;

    public int ConsecutiveFailures { get; private set; }

    public void Observe(int? percent) =>
        ConsecutiveFailures = percent is null ? Math.Min(ConsecutiveFailures + 1, FailureLimit) : 0;
}

/// <summary>Counts throttling readings in a row, so that a short burst of throttling does not stop a session.</summary>
public struct ThrottlingMonitor
{
    public const int ReadingLimit = 2;

    // Power events such as closing the lid cause extra checks. One that follows another check
    // closely sees the same burst, so it does not count.
    private static readonly double MinimumGapSeconds = LidddddConstants.SafetyCheckInterval.TotalSeconds / 2;

    private double lastCountedTickSeconds;

    public int ConsecutiveReadings { get; private set; }

    public void Observe(bool isThrottling, double tickSeconds)
    {
        if (!isThrottling)
        {
            ConsecutiveReadings = 0;
            return;
        }
        if (ConsecutiveReadings > 0 && tickSeconds - lastCountedTickSeconds < MinimumGapSeconds) return;
        ConsecutiveReadings = Math.Min(ConsecutiveReadings + 1, ReadingLimit);
        lastCountedTickSeconds = tickSeconds;
    }
}

public static class SessionPolicy
{
    public static void Validate(TimeSpan duration, int batteryFloor)
    {
        if (duration < LidddddConstants.MinimumDuration || duration > LidddddConstants.MaximumDuration)
            throw new LidddddException(LidddddError.InvalidDuration);
        if (!IsValidBatteryFloor(batteryFloor))
            throw new LidddddException(LidddddError.InvalidBatteryFloor);
    }

    public static bool IsValidRecord(SessionRecord record)
    {
        var start = record.StartTickSeconds;
        var end = record.EndTickSeconds;
        return double.IsFinite(start) && start >= 0 && double.IsFinite(end)
            && end >= start + LidddddConstants.MinimumDuration.TotalSeconds
            && end <= start + LidddddConstants.MaximumDuration.TotalSeconds
            && (record.BatteryFloor is not { } floor || IsValidBatteryFloor(floor))
            && (record.Original is not { } original || IsValidOriginal(original))
            && (record.PendingStopReason is not { } reason || Enum.IsDefined(reason));
    }

    // A session cannot start while both lid actions are off, so such a record is not one of ours.
    private static bool IsValidOriginal(OriginalSettings original) =>
        original.PowerPlan.Length is > 0 and <= 64
        && Enum.IsDefined(original.Lid.OnAC)
        && Enum.IsDefined(original.Lid.OnBattery)
        && !original.Lid.IsOff;

    private static bool IsValidBatteryFloor(int floor) =>
        floor is >= LidddddConstants.MinimumBatteryFloor and <= LidddddConstants.MaximumBatteryFloor;

    public static TimeSpan Remaining(SessionRecord record, double tickSeconds) =>
        TimeSpan.FromSeconds(Math.Max(0, record.EndTickSeconds - tickSeconds));

    /// <summary>Decides whether a running session must stop.</summary>
    /// <param name="lid">The setting in effect now, or null if it is unknown or the PC has no lid.</param>
    /// <param name="sleep">The same for the sleep timeout.</param>
    /// <returns>Why the session must stop, or null to let it continue.</returns>
    public static StopReason? Evaluate(
        SessionRecord record,
        double tickSeconds,
        int? batteryPercent,
        BatteryMonitor batteryMonitor,
        LidSetting? lid,
        SleepTimeout? sleep,
        ThermalReading thermal,
        ThrottlingMonitor throttlingMonitor)
    {
        if (record.PendingStopReason is { } pending) return pending;
        if (tickSeconds >= record.EndTickSeconds) return StopReason.Expired;
        if (record.BatteryFloor is { } floor)
        {
            if (batteryPercent is null && batteryMonitor.ConsecutiveFailures >= BatteryMonitor.FailureLimit)
                return StopReason.BatteryUnavailable;
            if (batteryPercent <= floor) return StopReason.BatteryFloor;
        }
        if (IsTooHot(thermal)) return StopReason.TemperatureLimit;
        if (throttlingMonitor.ConsecutiveReadings >= ThrottlingMonitor.ReadingLimit) return StopReason.ThermalSerious;
        // Last, because the reasons above also carry out the lid action.
        if (record.Original is not null && IsChanged(lid, sleep)) return StopReason.SleepSettingChanged;
        return null;
    }

    /// <summary>Whether someone else changed a setting that a session keeps off.</summary>
    public static bool IsChanged(LidSetting? lid, SleepTimeout? sleep) =>
        lid is { IsOff: false } || sleep is { IsNever: false };

    /// <summary>Whether the temperature alone forbids a session. Throttling only counts if it lasts.</summary>
    public static bool IsTooHot(ThermalReading thermal) =>
        thermal.TemperatureCelsius >= LidddddConstants.TemperatureCutoffCelsius;

    /// <summary>Why a session found in the store at launch ended: the process that owned it is gone.</summary>
    public static StopReason LeftoverReason(SessionRecord record, double tickSeconds) =>
        record.PendingStopReason
        ?? (tickSeconds < record.StartTickSeconds ? StopReason.Rebooted : StopReason.AppClosed);

    /// <summary>
    /// Whether to do what closing the lid would have done. Windows does not do it by itself when the
    /// setting returns while the lid is already closed. Only automatic stops qualify.
    /// </summary>
    public static bool RunsLidAction(StopReason reason) => reason
        is StopReason.Expired
        or StopReason.BatteryFloor
        or StopReason.BatteryUnavailable
        or StopReason.ThermalSerious
        or StopReason.TemperatureLimit;
}
