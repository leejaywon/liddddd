namespace Liddddd.Core.Tests;

public class MenuModelTests
{
    private static readonly EngineStatus Off = new(
        SessionState.Off, SessionMode.Laptop, null, false, true, 57, null, ThermalReading.Unavailable, null, null);

    private static readonly EngineStatus On = Off with
    {
        State = SessionState.On,
        Remaining = TimeSpan.FromHours(1),
        BatteryFloor = 20,
        Thermal = new(62, false, true),
    };

    private static IReadOnlyList<MenuItem> Build(
        EngineStatus status, Preferences? preferences = null, string? error = null, bool startAtLogin = false) =>
        MenuModel.Build(status, preferences ?? Preferences.Default, startAtLogin, error, "Stops soon", "0.9.0");

    private static string[] Texts(IReadOnlyList<MenuItem> items) =>
        [.. items.Select(item => item.Kind == MenuItemKind.Separator ? "-" : item.Text)];

    [Fact]
    public void OffOnALaptop()
    {
        var items = Build(Off);
        Assert.Equal(
            ["Start", "-", "Stop after: 4 hours", "Stop at battery: 20%", "-", "More", "Quit"], Texts(items));
        Assert.Equal(
            [
                MenuItemId.Start, MenuItemId.None, MenuItemId.Duration, MenuItemId.BatteryFloor,
                MenuItemId.None, MenuItemId.More, MenuItemId.Quit,
            ],
            items.Select(item => item.Id));

        var durations = items[2].Children;
        Assert.Equal(
            ["15 minutes", "30 minutes", "1 hour", "2 hours", "3 hours", "4 hours", "8 hours", "12 hours", "24 hours"], Texts(durations));
        Assert.Equal([15, 30, 60, 120, 180, 240, 480, 720, 1440], durations.Select(item => item.Value!.Value));
        Assert.Equal("4 hours", Assert.Single(durations, item => item.Checked).Text);
        Assert.All(durations, item => Assert.Equal(
            (MenuItemKind.Check, MenuItemId.SelectDuration, true), (item.Kind, item.Id, item.Enabled)));

        var floors = items[3].Children;
        Assert.Equal(["10%", "20%", "30%", "40%"], Texts(floors));
        Assert.Equal([10, 20, 30, 40], floors.Select(item => item.Value!.Value));
        Assert.Equal("20%", Assert.Single(floors, item => item.Checked).Text);
    }

    [Fact]
    public void OffOnADesktop()
    {
        var items = Build(
            Off with { Mode = SessionMode.Desktop, HasBattery = false, BatteryPercent = null },
            new(TimeSpan.FromMinutes(60), 20, KeepDisplayOn: true));
        Assert.Equal(["Start", "-", "Stop after: 1 hour", "Keep display on", "-", "More", "Quit"], Texts(items));
        Assert.Equal(
            (MenuItemKind.Check, MenuItemId.KeepDisplayOn, true), (items[3].Kind, items[3].Id, items[3].Checked));
    }

    [Fact]
    public void OffWithAnErrorAndALastStop()
    {
        var items = Build(
            Off with { LastStopReason = StopReason.BatteryFloor, LastStopBatteryFloor = 30 }, error: "It failed.");
        Assert.Equal(
            [
                "It failed.", "Start", "-", "Stop after: 4 hours", "Stop at battery: 20%", "-",
                "Stopped: battery reached 30%", "-", "More", "Quit",
            ],
            Texts(items));
        Assert.True(items[0].Warning);
        Assert.False(items[0].Enabled);
        Assert.False(items[6].Enabled);
        Assert.DoesNotContain(Build(Off with { LastStopReason = StopReason.User }), item => item.Id == MenuItemId.LastStop);
    }

    [Fact]
    public void AnUnknownPreferenceShowsTheDefault()
    {
        var texts = Texts(Build(Off, new(TimeSpan.FromMinutes(7), 25, false)));
        Assert.Contains("Stop after: 4 hours", texts);
        Assert.Contains("Stop at battery: 20%", texts);
    }

    [Fact]
    public void OnWithABattery()
    {
        var items = Build(On with { LastStopReason = StopReason.Expired });
        Assert.Equal(
            [
                "Stop", "-", "Stops soon", "57% · stops at 20%", "62°C · stops at 90°C", "-", "More",
                "Quit and Stop",
            ],
            Texts(items));
        Assert.Equal((MenuItemId.Stop, true), (items[0].Id, items[0].Enabled));
        Assert.All(items.Skip(2).Take(3), item => Assert.Equal(
            (MenuItemKind.Info, false, false), (item.Kind, item.Enabled, item.Warning)));
        Assert.Equal(MenuItemId.QuitAndStop, items[^1].Id);
    }

    [Fact]
    public void OnShowsWhyAStopFailed() =>
        Assert.Equal(["It failed.", "Stop"], Texts(Build(On, error: "It failed.")).Take(2));

    [Fact]
    public void OnWithoutABatteryHasNoBatteryRow()
    {
        var items = Build(On with
        {
            Mode = SessionMode.Desktop, HasBattery = false, BatteryPercent = null, BatteryFloor = null,
        });
        Assert.DoesNotContain(items, item => item.Id == MenuItemId.Battery);
        Assert.DoesNotContain(items, item => item.Id == MenuItemId.KeepDisplayOn);
    }

    [Theory]
    [InlineData(true, "Display stays on")]
    [InlineData(false, "Display can turn off")]
    public void OnADesktopShowsWhatTheSessionDoesWithTheDisplay(bool keepsDisplayOn, string text)
    {
        var status = On with { Mode = SessionMode.Desktop, KeepsDisplayOn = keepsDisplayOn };
        // The preference for the next session does not matter.
        var items = Build(status, Preferences.Default with { KeepDisplayOn = !keepsDisplayOn });
        Assert.Equal(["Stop", "-", "Stops soon", text], Texts(items).Take(4));
        Assert.Equal((MenuItemKind.Info, MenuItemId.Display, false), (items[3].Kind, items[3].Id, items[3].Warning));
    }

    [Fact]
    public void ALaptopAndAStoppedDesktopHaveNoDisplayRow()
    {
        Assert.DoesNotContain(Build(On), item => item.Id == MenuItemId.Display);
        Assert.DoesNotContain(Build(Off with { Mode = SessionMode.Desktop }), item => item.Id == MenuItemId.Display);
    }

    [Theory]
    [InlineData(84.9, true, "85°C · stops at 90°C", false)]
    [InlineData(85.0, true, "85°C · stops at 90°C", true)]
    [InlineData(null, true, "Stops if your PC gets too hot.", false)]
    [InlineData(null, false, "Temperature can’t be read on this PC.", false)]
    public void TemperatureRow(double? temperature, bool isAvailable, string text, bool warning)
    {
        var row = Assert.Single(
            Build(On with { Thermal = new(temperature, false, isAvailable) }),
            item => item.Id == MenuItemId.Temperature);
        Assert.Equal((text, warning), (row.Text, row.Warning));
    }

    [Fact]
    public void AlreadyOff()
    {
        var items = Build(Off with { State = SessionState.AlreadyOff, LastStopReason = StopReason.Expired });
        Assert.Equal(
            [
                "Closing the Lid Already Does Nothing", "This PC is set to stay awake when the lid closes.",
                "Liddddd isn’t managing it, so nothing will change it back.", "-", "Sleep When the Lid Closes",
                "-", "More", "Quit",
            ],
            Texts(items));
        Assert.Equal(MenuItemKind.Header, items[0].Kind);
        Assert.Equal(MenuItemId.RestoreLidAction, items[4].Id);
    }

    [Fact]
    public void Unknown()
    {
        var items = Build(Off with { State = SessionState.Unknown });
        Assert.Equal(
            [
                "Liddddd Can’t Check the Lid Setting", "Try again in a moment.", "-", "Check Again", "-", "More",
                "Quit",
            ],
            Texts(items));
        Assert.Equal(MenuItemId.CheckAgain, items[3].Id);
    }

    [Fact]
    public void MoreIsTheSameInEveryState()
    {
        foreach (var state in Enum.GetValues<SessionState>())
        {
            var more = Assert.Single(
                Build(On with { State = state }, startAtLogin: true),
                item => item.Id == MenuItemId.More);
            Assert.Equal(["Liddddd 0.9.0", "View on GitHub", "-", "Start at Login"], Texts(more.Children));
            Assert.Equal(
                [MenuItemId.Version, MenuItemId.ViewOnGitHub, MenuItemId.None, MenuItemId.StartAtLogin],
                more.Children.Select(item => item.Id));
            Assert.False(more.Children[0].Enabled);
            Assert.True(more.Children[3].Checked);
        }
    }
}
