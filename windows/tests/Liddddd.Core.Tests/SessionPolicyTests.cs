namespace Liddddd.Core.Tests;

public class SessionPolicyTests
{
    [Fact]
    public void DurationAndBatteryFloorBounds()
    {
        SessionPolicy.Validate(TimeSpan.FromSeconds(900), 10);
        SessionPolicy.Validate(TimeSpan.FromSeconds(86_400), 40);
        foreach (var duration in new[]
        {
            TimeSpan.FromSeconds(899.999), TimeSpan.FromSeconds(86_400.001), TimeSpan.Zero,
            TimeSpan.MinValue, TimeSpan.MaxValue,
        })
        {
            Assert.Equal(LidddddError.InvalidDuration, Fixture.ErrorOf(() => SessionPolicy.Validate(duration, 20)));
        }
        foreach (var floor in new[] { 9, 41, 50 })
        {
            Assert.Equal(
                LidddddError.InvalidBatteryFloor,
                Fixture.ErrorOf(() => SessionPolicy.Validate(TimeSpan.FromMinutes(15), floor)));
        }
    }

    [Fact]
    public void RecordValidation()
    {
        var record = Fixture.Record();
        Assert.True(SessionPolicy.IsValidRecord(record));
        Assert.True(SessionPolicy.IsValidRecord(record with { BatteryFloor = null, Original = null }));
        Assert.True(SessionPolicy.IsValidRecord(record with { EndTickSeconds = 86_500 }));
        Assert.True(SessionPolicy.IsValidRecord(Fixture.Record(new(LidAction.DoNothing, LidAction.ShutDown))));

        SessionRecord[] invalid =
        [
            record with { BatteryFloor = 41 },
            record with { BatteryFloor = 9 },
            record with { EndTickSeconds = double.PositiveInfinity },
            record with { EndTickSeconds = 86_501 },
            record with { EndTickSeconds = 999 },
            record with { StartTickSeconds = double.NegativeInfinity },
            record with { StartTickSeconds = -1 },
            record with { StartTickSeconds = double.NaN },
            record with { PendingStopReason = (StopReason)99 },
            record with { Original = new("", Fixture.BothSleep, Fixture.Timeouts) },
            record with { Original = new(new string('x', 65), Fixture.BothSleep, Fixture.Timeouts) },
            Fixture.Record(Fixture.Off),
            Fixture.Record(new((LidAction)4, LidAction.Sleep)),
        ];
        Assert.All(invalid, r => Assert.False(SessionPolicy.IsValidRecord(r), r.ToString()));
    }

    [Fact]
    public void RemainingTime()
    {
        Assert.Equal(TimeSpan.FromSeconds(899), SessionPolicy.Remaining(Fixture.Record(), 101));
        Assert.Equal(TimeSpan.Zero, SessionPolicy.Remaining(Fixture.Record(), 1_001));
    }

    [Fact]
    public void StopConditionsAndThresholds()
    {
        Assert.Null(Evaluate(tick: 999.999));
        Assert.Equal(StopReason.Expired, Evaluate(tick: 1_000));
        Assert.Equal(StopReason.Expired, Evaluate(tick: 1_001));
        Assert.Null(Evaluate(battery: 21));
        Assert.Equal(StopReason.BatteryFloor, Evaluate(battery: 20));
        Assert.Equal(StopReason.BatteryFloor, Evaluate(battery: 19));
        Assert.Null(Evaluate(thermal: new(89.999, false, true)));
        Assert.Null(Evaluate(thermal: new(null, false, true)));
        Assert.Equal(StopReason.TemperatureLimit, Evaluate(thermal: new(90, false, true)));
        Assert.Equal(StopReason.TemperatureLimit, Evaluate(thermal: new(90.001, false, true)));
        Assert.Equal(StopReason.TemperatureLimit, Evaluate(thermal: new(90, true, true)));
        Assert.Null(Evaluate(thermal: ThermalReading.Unavailable));
    }

    [Fact]
    public void EitherChangedValueStopsAndAnUnknownSettingDoesNot()
    {
        Assert.Equal(StopReason.SleepSettingChanged, Evaluate(setting: Fixture.BothSleep));
        Assert.Equal(StopReason.SleepSettingChanged, Evaluate(setting: new(LidAction.Sleep, LidAction.DoNothing)));
        Assert.Equal(StopReason.SleepSettingChanged, Evaluate(setting: new(LidAction.DoNothing, LidAction.Hibernate)));
        Assert.Null(Evaluate(unknownSetting: true));
        Assert.Equal(StopReason.SleepSettingChanged, Evaluate(sleep: new(600, 0)));
        Assert.Equal(StopReason.SleepSettingChanged, Evaluate(sleep: new(0, 1)));
        Assert.Equal(StopReason.SleepSettingChanged, Evaluate(unknownSetting: true, sleep: new(0, 1)));
        Assert.Equal(StopReason.Expired, Evaluate(tick: 1_000, setting: Fixture.BothSleep));
    }

    [Fact]
    public void PendingReasonWins()
    {
        foreach (var reason in new[]
        {
            StopReason.User, StopReason.StartFailed, StopReason.AppExit, StopReason.StateCorrupted,
        })
        {
            Assert.Equal(reason, Evaluate(tick: 1_001, record: Fixture.Record() with { PendingStopReason = reason }));
        }
    }

    [Fact]
    public void WithoutABatteryFloorTheBatteryIsIgnored()
    {
        var record = Fixture.Record() with { BatteryFloor = null };
        var monitor = new BatteryMonitor();
        for (var i = 0; i < 3; i++) monitor.Observe(null);
        Assert.Null(Evaluate(battery: null, monitor: monitor, record: record));
        Assert.Null(Evaluate(battery: 1, record: record));
    }

    [Fact]
    public void BatteryFailureThresholdAndReset()
    {
        var monitor = new BatteryMonitor();
        for (var i = 0; i < 2; i++)
        {
            monitor.Observe(null);
            Assert.Null(Evaluate(battery: null, monitor: monitor));
        }
        monitor.Observe(60);
        Assert.Equal(0, monitor.ConsecutiveFailures);
        for (var i = 0; i < 2; i++)
        {
            monitor.Observe(null);
            Assert.Null(Evaluate(battery: null, monitor: monitor));
        }
        for (var i = 0; i < 2; i++)
        {
            monitor.Observe(null);
            Assert.Equal(StopReason.BatteryUnavailable, Evaluate(battery: null, monitor: monitor));
        }
    }

    [Fact]
    public void ThrottlingThresholdAndReset()
    {
        var throttling = new ThermalReading(50, true, true);
        var monitor = new ThrottlingMonitor();
        monitor.Observe(true, 100);
        Assert.Null(Evaluate(thermal: throttling, throttling: monitor));
        monitor.Observe(false, 115);
        Assert.Equal(0, monitor.ConsecutiveReadings);
        monitor.Observe(true, 130);
        Assert.Null(Evaluate(thermal: throttling, throttling: monitor));
        foreach (var tick in new[] { 145, 160 })
        {
            monitor.Observe(true, tick);
            Assert.Equal(StopReason.ThermalSerious, Evaluate(thermal: throttling, throttling: monitor));
        }
    }

    [Fact]
    public void AThrottlingReadingRightAfterAnotherDoesNotCount()
    {
        var monitor = new ThrottlingMonitor();
        monitor.Observe(true, 0);
        monitor.Observe(true, 0);
        monitor.Observe(true, 7);
        Assert.Equal(1, monitor.ConsecutiveReadings);
        monitor.Observe(true, 15);
        Assert.Equal(2, monitor.ConsecutiveReadings);
    }

    [Fact]
    public void OnlyAutomaticSafetyStopsRunTheLidAction()
    {
        var running = Enum.GetValues<StopReason>().Where(SessionPolicy.RunsLidAction);
        Assert.Equal(
            [
                StopReason.Expired, StopReason.BatteryFloor, StopReason.BatteryUnavailable,
                StopReason.ThermalSerious, StopReason.TemperatureLimit,
            ],
            running);
    }

    [Fact]
    public void StoredPreferencesFallBackToTheDefaults()
    {
        Assert.Equal(TimeSpan.FromMinutes(30), Choices.DurationOrDefault(TimeSpan.FromMinutes(30)));
        Assert.Equal(TimeSpan.FromHours(4), Choices.DurationOrDefault(TimeSpan.FromMinutes(31)));
        Assert.Equal(40, Choices.BatteryFloorOrDefault(40));
        Assert.Equal(20, Choices.BatteryFloorOrDefault(0));
        Assert.All(Choices.Durations, d => Assert.All(
            Choices.BatteryFloors, floor => SessionPolicy.Validate(d.Duration, floor)));
    }

    private static StopReason? Evaluate(
        double tick = 100,
        int? battery = 50,
        BatteryMonitor monitor = default,
        LidSetting? setting = null,
        bool unknownSetting = false,
        SleepTimeout? sleep = null,
        ThermalReading? thermal = null,
        ThrottlingMonitor throttling = default,
        SessionRecord? record = null) =>
        SessionPolicy.Evaluate(
            record ?? Fixture.Record(), tick, battery, monitor,
            unknownSetting ? null : setting ?? Fixture.Off,
            sleep ?? (unknownSetting ? null : Fixture.Never), thermal ?? new(50, false, true), throttling);
}
