namespace Liddddd.Core.Tests;

public class ThermalReadingTests
{
    [Fact]
    public void NoZoneIsUnavailable() =>
        Assert.Equal(ThermalReading.Unavailable, ThermalReading.FromZones([], []));

    [Fact]
    public void TheHottestPlausibleZoneCounts()
    {
        var reading = ThermalReading.FromZones([0, 3_001.5, 3_351.5, 2_731.5, 4_232], [100, 100]);
        Assert.Equal(62, reading.TemperatureCelsius!.Value, 6);
        Assert.False(reading.IsThrottling);
        Assert.True(reading.IsAvailable);
    }

    [Fact]
    public void ZonesWithoutAPlausibleTemperatureStillReportThrottling()
    {
        Assert.Equal(new ThermalReading(null, false, true), ThermalReading.FromZones([0], [100]));
        Assert.Equal(new ThermalReading(null, true, true), ThermalReading.FromZones([0], [100, 80]));
        Assert.Equal(new ThermalReading(null, true, true), ThermalReading.FromZones([], [99]));
    }
}
