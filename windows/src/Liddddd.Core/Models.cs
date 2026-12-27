using System.Text.Json.Serialization;

namespace Liddddd.Core;

/// <summary>What Windows does when the lid closes. The numbers are the Windows power setting's own.</summary>
public enum LidAction
{
    DoNothing = 0,
    Sleep = 1,
    Hibernate = 2,
    ShutDown = 3,
}

public enum PowerSource
{
    AC,
    Battery,
}

/// <summary>The lid close action of one power plan, which Windows keeps separately for AC and battery.</summary>
public sealed record LidSetting(LidAction OnAC, LidAction OnBattery)
{
    /// <summary>Closing the lid does nothing on either power source.</summary>
    [JsonIgnore]
    public bool IsOff => OnAC == LidAction.DoNothing && OnBattery == LidAction.DoNothing;

    public LidAction For(PowerSource source) => source == PowerSource.AC ? OnAC : OnBattery;
}

/// <summary>After how many idle seconds one power plan lets the PC sleep. 0 means never.</summary>
public sealed record SleepTimeout(uint OnAC, uint OnBattery)
{
    /// <summary>The PC does not sleep when idle, on either power source.</summary>
    [JsonIgnore]
    public bool IsNever => OnAC == 0 && OnBattery == 0;

    public uint For(PowerSource source) => source == PowerSource.AC ? OnAC : OnBattery;
}

/// <summary>The settings a session replaced, and the power plan they belong to.</summary>
public sealed record OriginalSettings(string PowerPlan, LidSetting Lid, SleepTimeout Sleep);

public enum StopReason
{
    User,
    Expired,
    BatteryFloor,
    BatteryUnavailable,
    Rebooted,
    AppClosed,
    SleepSettingChanged,
    ThermalSerious,
    TemperatureLimit,
    StateCorrupted,
    StartFailed,
    AppExit,
}

/// <summary>The saved evidence of a session, written before anything on the PC changes.</summary>
/// <param name="StartTickSeconds">When the session started, on <see cref="IClock.TickSeconds"/>.</param>
/// <param name="EndTickSeconds">When the session expires, on the same clock.</param>
/// <param name="BatteryFloor">Null if the PC had no battery when the session started.</param>
/// <param name="Original">Null for a desktop session, which changes no power setting.</param>
/// <param name="KeepDisplayOn">Always false for a laptop session.</param>
/// <param name="PendingStopReason">Set once the session is stopping but has not finished.</param>
public sealed record SessionRecord(
    double StartTickSeconds,
    double EndTickSeconds,
    int? BatteryFloor,
    OriginalSettings? Original,
    bool KeepDisplayOn,
    StopReason? PendingStopReason = null);

/// <param name="BatteryFloor">Only set when the battery floor was the reason.</param>
public sealed record StopEvent(StopReason Reason, DateTimeOffset StoppedAt, int? BatteryFloor = null)
{
    internal static StopEvent For(SessionRecord record, StopReason reason, DateTimeOffset now) =>
        new(reason, now, reason == StopReason.BatteryFloor ? record.BatteryFloor : null);
}
