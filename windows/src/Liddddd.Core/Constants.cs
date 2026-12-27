namespace Liddddd.Core;

public static class LidddddConstants
{
    public const string ProductName = "Liddddd";
    public const string RepositoryUrl = "https://github.com/leejaywon/liddddd";

    public static readonly TimeSpan MinimumDuration = TimeSpan.FromMinutes(15);
    public static readonly TimeSpan MaximumDuration = TimeSpan.FromHours(24);
    public const int MinimumBatteryFloor = 10;
    public const int MaximumBatteryFloor = 40;
    public const double TemperatureCutoffCelsius = 90;

    public static readonly TimeSpan FirstSafetyCheckDelay = TimeSpan.FromSeconds(5);
    public static readonly TimeSpan SafetyCheckInterval = TimeSpan.FromSeconds(15);
}

public sealed record DurationChoice(int Minutes, string Title)
{
    public TimeSpan Duration => TimeSpan.FromMinutes(Minutes);
}

/// <summary>What the menu offers. A stored preference that is not a choice falls back to the default.</summary>
public static class Choices
{
    public static readonly TimeSpan DefaultDuration = TimeSpan.FromHours(4);
    public const int DefaultBatteryFloor = 20;

    public static IReadOnlyList<DurationChoice> Durations { get; } =
    [
        new(15, "15 minutes"),
        new(30, "30 minutes"),
        new(60, "1 hour"),
        new(120, "2 hours"),
        new(180, "3 hours"),
        new(240, "4 hours"),
        new(480, "8 hours"),
        new(720, "12 hours"),
        new(1440, "24 hours"),
    ];

    public static IReadOnlyList<int> BatteryFloors { get; } = [10, 20, 30, 40];

    public static TimeSpan DurationOrDefault(TimeSpan stored) =>
        Durations.Any(choice => choice.Duration == stored) ? stored : DefaultDuration;

    public static int BatteryFloorOrDefault(int stored) =>
        BatteryFloors.Contains(stored) ? stored : DefaultBatteryFloor;
}
