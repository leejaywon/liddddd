using System.Globalization;

namespace Liddddd.Core.Tests;

public class MenuTextTests
{
    private static readonly DateTimeOffset Now = new(1970, 1, 1, 16, 1, 29, TimeSpan.Zero);

    private static string Countdown(double seconds, string culture = "en-GB") =>
        MenuText.Countdown(
            TimeSpan.FromSeconds(seconds), Now, CultureInfo.GetCultureInfo(culture), TimeZoneInfo.Utc)
            .Replace('\u202F', ' ').Replace('\u00A0', ' ');

    [Fact]
    public void CountdownUsesTheCultureAndRoundsMinutesUp()
    {
        Assert.Equal("Stops at 4:30 PM · 29 min left", Countdown(28 * 60 + 31, "en-US"));
        Assert.Equal("Stops at 19:12 · 3 hr 12 min left", Countdown(3 * 3600 + 11 * 60 + 29));
        Assert.Equal("Stops at 17:01 · 1 hr left", Countdown(3600));
        Assert.Equal("Stops at 16:02 · 1 min left", Countdown(60));
        Assert.Equal("Stops in less than 1 min", Countdown(59.9));
        Assert.Equal("Stops in less than 1 min", Countdown(-1));
    }

    [Fact]
    public void CountdownUsesTheTimeZone()
    {
        var zone = TimeZoneInfo.CreateCustomTimeZone("test", TimeSpan.FromHours(9), null, null);
        var text = MenuText.Countdown(
            TimeSpan.FromHours(1), Now, CultureInfo.GetCultureInfo("en-GB"), zone);
        Assert.Equal("Stops at 02:01 · 1 hr left", text);
    }

    [Theory]
    [InlineData(StopReason.Expired, "time limit reached")]
    [InlineData(StopReason.BatteryFloor, "battery reached 30%")]
    [InlineData(StopReason.BatteryUnavailable, "battery level could not be read")]
    [InlineData(StopReason.Rebooted, "your PC restarted")]
    [InlineData(StopReason.AppClosed, "Liddddd closed unexpectedly")]
    [InlineData(StopReason.SleepSettingChanged, "another app changed the lid or sleep setting")]
    [InlineData(StopReason.ThermalSerious, "your PC got too hot")]
    [InlineData(StopReason.TemperatureLimit, "your PC got too hot")]
    [InlineData(StopReason.StateCorrupted, "saved session was damaged")]
    public void AutomaticStopsHaveText(StopReason reason, string text) =>
        Assert.Equal($"Stopped: {text}", MenuText.StopReason(reason, 30));

    [Fact]
    public void OtherStopsHaveNone()
    {
        Assert.Equal("Stopped: battery was low", MenuText.StopReason(StopReason.BatteryFloor, null));
        foreach (var reason in new StopReason?[]
        {
            null, StopReason.User, StopReason.StartFailed, StopReason.AppExit,
        })
        {
            Assert.Null(MenuText.StopReason(reason, 20));
        }
    }

    [Fact]
    public void EveryErrorHasAMessage() =>
        Assert.All(Enum.GetValues<LidddddError>(), error => Assert.EndsWith(".", new LidddddException(error).Message));

    [Theory]
    [InlineData(null, false, "Liddddd")]
    [InlineData("1 hr left", false, "1 hr left")]
    [InlineData("1 hr left", true, "1 hr left · Display stays on")]
    public void Tooltip(string? countdown, bool keepsDisplayOn, string expected) =>
        Assert.Equal(expected, MenuText.Tooltip(countdown, keepsDisplayOn));
}
