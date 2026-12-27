namespace Liddddd.Core;

public enum LidddddError
{
    InvalidDuration,
    InvalidBatteryFloor,
    SessionExists,
    AlreadyOff,
    BatteryUnavailable,
    BatteryAtFloor,
    TooHot,
    StopSessionFirst,
    ShuttingDown,
    LidSettingUnreadable,
    LidSettingWriteFailed,
    LidSettingUnconfirmed,
    SleepTimeoutUnreadable,
    SleepTimeoutWriteFailed,
    SleepTimeoutUnconfirmed,
    StayAwakeFailed,
    WatchdogFailed,
    StoreInaccessible,
    StartAtLoginFailed,
}

/// <summary>An expected failure. <see cref="Exception.Message"/> is written for the user.</summary>
public sealed class LidddddException(LidddddError error, Exception? inner = null)
    : Exception(MessageFor(error), inner)
{
    public LidddddError Error { get; } = error;

    /// <summary>Gives a platform failure, whose own text may be technical, a message for the user.</summary>
    internal static void Wrap(LidddddError error, Action action)
    {
        try
        {
            action();
        }
        catch (Exception e) when (e is not LidddddException)
        {
            throw new LidddddException(error, e);
        }
    }

    private static string MessageFor(LidddddError error) => error switch
    {
        LidddddError.InvalidDuration => "Duration must be between 15 minutes and 24 hours.",
        LidddddError.InvalidBatteryFloor => "Battery floor must be between 10% and 40%.",
        LidddddError.SessionExists => "Liddddd already has a session.",
        LidddddError.AlreadyOff => "Closing the lid already does nothing on your PC.",
        LidddddError.BatteryUnavailable => "Liddddd could not check your battery level.",
        LidddddError.BatteryAtFloor => "Your battery is at or below the stop level.",
        LidddddError.TooHot => "Your PC is too hot to start Liddddd.",
        LidddddError.StopSessionFirst => "Turn off Liddddd first.",
        LidddddError.ShuttingDown => "Liddddd is shutting down.",
        LidddddError.LidSettingUnreadable => "Could not read your PC’s lid setting.",
        LidddddError.LidSettingWriteFailed => "Could not change your PC’s lid setting.",
        LidddddError.LidSettingUnconfirmed => "Could not confirm your PC’s lid setting.",
        LidddddError.SleepTimeoutUnreadable => "Could not read your PC’s sleep timeout.",
        LidddddError.SleepTimeoutWriteFailed => "Could not change your PC’s sleep timeout.",
        LidddddError.SleepTimeoutUnconfirmed => "Could not confirm your PC’s sleep timeout.",
        LidddddError.StayAwakeFailed => "Could not keep your PC awake.",
        LidddddError.WatchdogFailed => "Liddddd could not start its safety watchdog.",
        LidddddError.StoreInaccessible => "Liddddd could not access its saved state.",
        LidddddError.StartAtLoginFailed => "Could not change whether Liddddd starts at login.",
        _ => throw new ArgumentOutOfRangeException(nameof(error)),
    };
}
