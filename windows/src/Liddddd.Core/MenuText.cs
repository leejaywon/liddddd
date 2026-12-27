using System.Globalization;

namespace Liddddd.Core;

public static class MenuText
{
    internal const string DisplayStaysOn = "Display stays on";

    /// <param name="culture">Formats the time. Defaults to the current culture.</param>
    /// <param name="timeZone">Defaults to the PC's time zone.</param>
    public static string Countdown(
        TimeSpan remaining,
        DateTimeOffset now,
        CultureInfo? culture = null,
        TimeZoneInfo? timeZone = null)
    {
        if (remaining < TimeSpan.FromMinutes(1)) return "Stops in less than 1 min";

        var minutes = (long)Math.Ceiling(remaining.TotalMinutes);
        var (hours, remainder) = Math.DivRem(minutes, 60);
        var left = (hours, remainder) switch
        {
            (0, _) => $"{minutes} min",
            (_, 0) => $"{hours} hr",
            _ => $"{hours} hr {remainder} min",
        };
        var end = TimeZoneInfo.ConvertTime(now + remaining, timeZone ?? TimeZoneInfo.Local);
        return $"Stops at {end.ToString("t", culture ?? CultureInfo.CurrentCulture)} · {left} left";
    }

    /// <summary>The tray icon's tooltip.</summary>
    /// <param name="countdown">From <see cref="Countdown"/>, or null while off.</param>
    public static string Tooltip(string? countdown, bool keepsDisplayOn) => countdown is null
        ? LidddddConstants.ProductName : keepsDisplayOn ? $"{countdown} · {DisplayStaysOn}" : countdown;

    /// <returns>Null for reasons the user caused or already knows about.</returns>
    public static string? StopReason(StopReason? reason, int? batteryFloor) => reason switch
    {
        Core.StopReason.Expired => "Stopped: time limit reached",
        Core.StopReason.BatteryFloor => batteryFloor is { } floor
            ? $"Stopped: battery reached {floor}%" : "Stopped: battery was low",
        Core.StopReason.BatteryUnavailable => "Stopped: battery level could not be read",
        Core.StopReason.Rebooted => "Stopped: your PC restarted",
        Core.StopReason.AppClosed => "Stopped: Liddddd closed unexpectedly",
        Core.StopReason.SleepSettingChanged => "Stopped: another app changed the lid or sleep setting",
        Core.StopReason.ThermalSerious or Core.StopReason.TemperatureLimit => "Stopped: your PC got too hot",
        Core.StopReason.StateCorrupted => "Stopped: saved session was damaged",
        _ => null,
    };
}
