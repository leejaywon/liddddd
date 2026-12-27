using System.Globalization;

namespace Liddddd.Core;

public enum MenuItemKind
{
    Header,
    Info,
    Action,
    Check,
    Submenu,
    Separator,
}

/// <summary>What a row is, for dispatching a click or picking an icon.</summary>
public enum MenuItemId
{
    None,

    // Commands
    Start,
    Stop,
    RestoreLidAction,
    CheckAgain,
    /// <summary><see cref="MenuItem.Value"/> is the number of minutes.</summary>
    SelectDuration,
    /// <summary><see cref="MenuItem.Value"/> is the percentage.</summary>
    SelectBatteryFloor,
    KeepDisplayOn,
    ViewOnGitHub,
    StartAtLogin,
    Quit,
    QuitAndStop,

    // Rows and submenus
    Version,
    Error,
    Countdown,
    Display,
    /// <summary><see cref="MenuItem.Value"/> is the percentage.</summary>
    Battery,
    Temperature,
    LastStop,
    Duration,
    BatteryFloor,
    More,
}

public sealed record MenuItem(MenuItemKind Kind, MenuItemId Id = MenuItemId.None, string Text = "")
{
    /// <summary>Whether the row can be chosen. Headers, information and separators never can.</summary>
    public bool Enabled => Kind is MenuItemKind.Action or MenuItemKind.Check or MenuItemKind.Submenu;
    public bool Checked { get; init; }
    public bool Warning { get; init; }
    public int? Value { get; init; }
    public IReadOnlyList<MenuItem> Children { get; init; } = [];
}

/// <summary>The structure and wording of the tray menu.</summary>
public static class MenuModel
{
    private const double TemperatureWarningMargin = 5;

    /// <param name="error">Why the last operation failed, or null.</param>
    /// <param name="countdown">From <see cref="MenuText.Countdown"/>. Only shown while on.</param>
    public static IReadOnlyList<MenuItem> Build(
        EngineStatus status,
        Preferences preferences,
        bool startAtLogin,
        string? error,
        string? countdown,
        string appVersion)
    {
        var items = new List<MenuItem>();
        if (error is not null) items.Add(Info(error, MenuItemId.Error, warning: true));

        switch (status.State)
        {
            case SessionState.Off:
                AddOff(items, status, preferences);
                break;
            case SessionState.On:
                AddOn(items, status, countdown);
                break;
            case SessionState.AlreadyOff:
                items.Add(Header("Closing the Lid Already Does Nothing"));
                items.Add(Info("This PC is set to stay awake when the lid closes."));
                items.Add(Info("Liddddd isn’t managing it, so nothing will change it back."));
                items.Add(Separator);
                items.Add(Action(MenuItemId.RestoreLidAction, "Sleep When the Lid Closes"));
                break;
            case SessionState.Unknown:
                items.Add(Header("Liddddd Can’t Check the Lid Setting"));
                items.Add(Info("Try again in a moment."));
                items.Add(Separator);
                items.Add(Action(MenuItemId.CheckAgain, "Check Again"));
                break;
        }

        items.Add(Separator);
        items.Add(More(startAtLogin, appVersion));
        items.Add(status.State == SessionState.On
            ? Action(MenuItemId.QuitAndStop, "Quit and Stop") : Action(MenuItemId.Quit, "Quit"));
        return items;
    }

    private static void AddOff(List<MenuItem> items, EngineStatus status, Preferences preferences)
    {
        items.Add(Action(MenuItemId.Start, "Start"));
        items.Add(Separator);

        var duration = Choices.DurationOrDefault(preferences.Duration);
        items.Add(Submenu(
            MenuItemId.Duration,
            $"Stop after: {Choices.Durations.First(choice => choice.Duration == duration).Title}",
            Choices.Durations.Select(choice => Check(
                MenuItemId.SelectDuration, choice.Title, choice.Duration == duration, choice.Minutes))));

        if (status.HasBattery)
        {
            var floor = Choices.BatteryFloorOrDefault(preferences.BatteryFloor);
            items.Add(Submenu(
                MenuItemId.BatteryFloor,
                $"Stop at battery: {floor}%",
                Choices.BatteryFloors.Select(percent => Check(
                    MenuItemId.SelectBatteryFloor, $"{percent}%", percent == floor, percent))));
        }

        if (status.Mode == SessionMode.Desktop)
            items.Add(Check(MenuItemId.KeepDisplayOn, "Keep display on", preferences.KeepDisplayOn));

        if (MenuText.StopReason(status.LastStopReason, status.LastStopBatteryFloor) is { } lastStop)
        {
            items.Add(Separator);
            items.Add(Info(lastStop, MenuItemId.LastStop));
        }
    }

    private static void AddOn(List<MenuItem> items, EngineStatus status, string? countdown)
    {
        items.Add(Action(MenuItemId.Stop, "Stop"));
        items.Add(Separator);
        if (countdown is not null) items.Add(Info(countdown, MenuItemId.Countdown));
        if (status.Mode == SessionMode.Desktop)
        {
            items.Add(Info(
                status.KeepsDisplayOn ? MenuText.DisplayStaysOn : "Display can turn off", MenuItemId.Display));
        }
        if (status is { BatteryPercent: { } percent, BatteryFloor: { } floor })
            items.Add(Info($"{percent}% · stops at {floor}%", MenuItemId.Battery) with { Value = percent });
        items.Add(TemperatureRow(status.Thermal));
    }

    private static MenuItem TemperatureRow(ThermalReading thermal)
    {
        const double cutoff = LidddddConstants.TemperatureCutoffCelsius;
        return thermal switch
        {
            { IsAvailable: false } =>
                Info("Temperature can’t be read on this PC.", MenuItemId.Temperature),
            { TemperatureCelsius: { } reading } => Info(
                string.Create(CultureInfo.InvariantCulture, $"{reading:F0}°C · stops at {cutoff:F0}°C"),
                MenuItemId.Temperature,
                warning: reading >= cutoff - TemperatureWarningMargin),
            _ => Info("Stops if your PC gets too hot.", MenuItemId.Temperature),
        };
    }

    private static MenuItem More(bool startAtLogin, string appVersion) => Submenu(
        MenuItemId.More,
        "More",
        [
            Info($"{LidddddConstants.ProductName} {appVersion}", MenuItemId.Version),
            Action(MenuItemId.ViewOnGitHub, "View on GitHub"),
            Separator,
            Check(MenuItemId.StartAtLogin, "Start at Login", startAtLogin),
        ]);

    private static readonly MenuItem Separator = new(MenuItemKind.Separator);

    private static MenuItem Header(string text) => new(MenuItemKind.Header, Text: text);

    private static MenuItem Info(string text, MenuItemId id = MenuItemId.None, bool warning = false) =>
        new(MenuItemKind.Info, id, text) { Warning = warning };

    private static MenuItem Action(MenuItemId id, string text) => new(MenuItemKind.Action, id, text);

    private static MenuItem Check(MenuItemId id, string text, bool isChecked, int? value = null) =>
        new(MenuItemKind.Check, id, text) { Checked = isChecked, Value = value };

    private static MenuItem Submenu(MenuItemId id, string text, IEnumerable<MenuItem> children) =>
        new(MenuItemKind.Submenu, id, text) { Children = [.. children] };
}
