namespace Liddddd.Core;

/// <param name="HasBattery">
/// Stays true when a battery that was seen before cannot be read, so that a failure is not mistaken
/// for a PC without a battery.
/// </param>
/// <param name="Percent">0 to 100, or null if the level cannot be read.</param>
/// <param name="Source">What powers the PC now. AC when Windows cannot tell.</param>
public sealed record BatteryReading(bool HasBattery, int? Percent, PowerSource Source);

/// <param name="IsAvailable">False if this PC offers neither a temperature nor a throttling signal.</param>
public sealed record ThermalReading(double? TemperatureCelsius, bool IsThrottling, bool IsAvailable)
{
    public static ThermalReading Unavailable { get; } = new(null, false, false);

    /// <summary>Combines the readings of all thermal zones into one. The hottest plausible zone counts,
    /// because firmware reports zones without a sensor as absolute zero or a constant.</summary>
    /// <param name="tenthsOfKelvin">One temperature for each zone that has one.</param>
    /// <param name="passiveLimits">Percent of full speed that cooling allows, for each zone that has one.</param>
    public static ThermalReading FromZones(
        IReadOnlyCollection<double> tenthsOfKelvin, IReadOnlyCollection<double> passiveLimits)
    {
        if (tenthsOfKelvin.Count == 0 && passiveLimits.Count == 0) return Unavailable;
        var plausible = tenthsOfKelvin.Select(value => value / 10 - 273.15).Where(value => value is >= 1 and <= 150);
        return new ThermalReading(
            plausible.Select(value => (double?)value).Max(), passiveLimits.Any(limit => limit < 100), true);
    }
}

public enum AwakeMode
{
    /// <summary>Windows may sleep on its own again.</summary>
    None,
    System,
    SystemAndDisplay,
}

/// <summary>
/// The PC, as the engine sees it. The engine calls it on its caller's thread while holding its lock.
/// Reads report a failure in their result and do not throw. Writes throw.
/// </summary>
public interface IPowerControl
{
    /// <summary>False selects desktop mode. It does not change while the app runs.</summary>
    bool HasLid { get; }

    /// <summary>True only when the lid is known to be closed.</summary>
    bool IsLidClosed { get; }

    /// <summary>
    /// An identifier of the active power plan, or null if it cannot be read. Windows keeps these
    /// settings per plan, so a session has to restore the plan it changed, not the active one.
    /// </summary>
    string? ActivePowerPlan { get; }

    /// <summary>False only when the plan is known to be gone. A failed lookup is true.</summary>
    bool PowerPlanExists(string powerPlan);

    /// <summary>Null if either value cannot be read or is not a <see cref="LidAction"/>.</summary>
    LidSetting? ReadLidSetting(string powerPlan);

    /// <summary>Changes one value. It must take effect at once if the plan is active, and must not
    /// activate the plan if it is not.</summary>
    void WriteLidAction(string powerPlan, PowerSource source, LidAction action);

    /// <summary>Null if either value cannot be read.</summary>
    SleepTimeout? ReadSleepTimeout(string powerPlan);

    /// <summary>Changes one value, like <see cref="WriteLidAction"/>.</summary>
    void WriteSleepTimeout(string powerPlan, PowerSource source, uint seconds);

    BatteryReading ReadBattery();

    ThermalReading ReadThermal();

    /// <summary>Replaces the previous request. The engine repeats the current mode at every safety
    /// check. <see cref="AwakeMode.None"/> must not throw.</summary>
    void SetAwakeMode(AwakeMode mode);

    /// <summary>Starts to sleep, hibernate or shut down, and returns without waiting for it. Called
    /// last, after the session has ended.</summary>
    void ExecuteLidAction(LidAction action);
}

public interface IClock
{
    /// <summary>Seconds on a clock that never goes back, keeps counting during sleep and starts
    /// again when the PC does.</summary>
    double TickSeconds { get; }

    DateTimeOffset Now { get; }
}

/// <summary>
/// A second process that calls <see cref="SessionRecovery.Recover"/> if this one dies during a
/// session. It runs only while a saved record and changed power settings can exist.
/// </summary>
public interface IWatchdog
{
    /// <summary>Returns once the watchdog is watching. Throws if it cannot start.</summary>
    void Start();

    /// <summary>Ends the watchdog without a recovery. Does nothing if it is not running. Must not throw.</summary>
    void Stop();
}

public abstract record SessionLoad
{
    private SessionLoad() { }

    public sealed record Missing : SessionLoad;

    /// <summary>There is a record, but it cannot be understood.</summary>
    public sealed record Corrupt : SessionLoad;

    public sealed record Stored(SessionRecord Record) : SessionLoad;
}

/// <summary>
/// Every method throws if the storage cannot be accessed. That is neither missing nor corrupt: the
/// record may be intact, so the engine tries again later.
/// </summary>
public interface ISessionStore
{
    SessionLoad Load();

    /// <summary>Replaces the record as a whole, or leaves the previous one.</summary>
    void Save(SessionRecord record);

    void Clear();

    /// <summary>Null if there is none or it cannot be understood.</summary>
    StopEvent? LoadLastStop();

    void SaveLastStop(StopEvent stop);

    void ClearLastStop();
}
