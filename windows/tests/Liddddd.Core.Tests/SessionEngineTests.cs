namespace Liddddd.Core.Tests;

public class SessionEngineTests
{
    private readonly Fixture pc = new();

    // Start

    [Fact]
    public void StartSavesThenWatchesThenChangesTheSettingThenStaysAwake()
    {
        var engine = pc.Engine();
        Fixture.Start(engine);

        Assert.Equal(
            [
                "save", "watchdog start", "write AC DoNothing", "write Battery DoNothing", "write sleep AC 0",
                "write sleep Battery 0", "awake System",
            ],
            pc.Log);
        Assert.Equal(Fixture.Record(), pc.Store.Record);
        var status = engine.GetStatus();
        Assert.Equal(SessionState.On, status.State);
        Assert.Equal(SessionMode.Laptop, status.Mode);
        Assert.Equal(TimeSpan.FromMinutes(15), status.Remaining);
        Assert.Equal(80, status.BatteryPercent);
        Assert.Equal(20, status.BatteryFloor);
        Assert.True(engine.NeedsSafetyChecks);
    }

    [Fact]
    public void StartRefusalsChangeNothing()
    {
        AssertRefused(LidddddError.AlreadyOff, p => p.Setting = Fixture.Off);
        AssertRefused(LidddddError.LidSettingUnreadable, p => p.ReadsFail = true);
        AssertRefused(LidddddError.LidSettingUnreadable, p => p.ActivePowerPlan = null);
        AssertRefused(LidddddError.SleepTimeoutUnreadable, p => p.SleepReadsFail = true);
        AssertRefused(LidddddError.BatteryAtFloor, p => p.Battery = p.Battery with { Percent = 20 });
        AssertRefused(LidddddError.BatteryUnavailable, p => p.Battery = p.Battery with { Percent = null });
        AssertRefused(LidddddError.TooHot, p => p.Thermal = new(90, false, true));
        AssertRefused(LidddddError.TooHot, p => p.Thermal = new(90, true, true));

        static void AssertRefused(LidddddError expected, Action<FakePower> arrange)
        {
            var pc = new Fixture();
            arrange(pc.Power);
            Assert.Equal(expected, Fixture.ErrorOf(() => Fixture.Start(pc.Engine())));
            Assert.Empty(pc.Log);
        }
    }

    [Fact]
    public void StartRefusesASecondSessionAndInvalidValues()
    {
        var engine = pc.Started();
        Assert.Equal(LidddddError.SessionExists, Fixture.ErrorOf(() => Fixture.Start(engine)));
        Assert.Equal(LidddddError.InvalidBatteryFloor, Fixture.ErrorOf(() => Fixture.Start(engine, batteryFloor: 9)));
        Assert.Empty(pc.Log);
    }

    [Fact]
    public void StartWithoutTemperatureProtectionIsAllowed()
    {
        pc.Power.Thermal = ThermalReading.Unavailable;
        var status = pc.Started().GetStatus();
        Assert.Equal(SessionState.On, status.State);
        Assert.False(status.Thermal.IsAvailable);
    }

    [Fact]
    public void FailedSaveChangesNothing()
    {
        pc.Store.SavesFail = true;
        var engine = pc.Engine();
        Assert.Equal(LidddddError.StoreInaccessible, Fixture.ErrorOf(() => Fixture.Start(engine)));
        Assert.Equal(Fixture.BothSleep, pc.Power.Setting);
        Assert.DoesNotContain(pc.Log, entry => entry.StartsWith("write"));

        pc.Store.SavesFail = false;
        Fixture.Start(engine);
        Assert.Equal(SessionState.On, engine.GetStatus().State);
    }

    [Fact]
    public void FailedWatchdogChangesNothing()
    {
        pc.Watchdog.Fails = true;
        Assert.Equal(LidddddError.WatchdogFailed, Fixture.ErrorOf(() => Fixture.Start(pc.Engine())));
        Assert.DoesNotContain(pc.Log, entry => entry.StartsWith("write"));
        Assert.True(pc.Store.IsEmpty);
    }

    [Fact]
    public void FailedWriteRollsBackTheValueThatChanged()
    {
        pc.Power.OnWrite = (source, _) => source == PowerSource.Battery ? (true, false) : (false, true);
        var engine = pc.Engine();
        Assert.Equal(LidddddError.LidSettingWriteFailed, Fixture.ErrorOf(() => Fixture.Start(engine)));
        Assert.Equal(
            [
                "save", "watchdog start", "write AC DoNothing", "write Battery DoNothing",
                "save pending StartFailed", "write AC Sleep", "clear", "watchdog stop",
            ],
            pc.Log);
        Assert.Equal(Fixture.BothSleep, pc.Power.Setting);
        Assert.Equal(StopReason.StartFailed, engine.GetStatus().LastStopReason);
    }

    [Fact]
    public void WriteWithoutEffectFailsVerification()
    {
        pc.Power.IgnoreWrites = true;
        Assert.Equal(LidddddError.LidSettingUnconfirmed, Fixture.ErrorOf(() => Fixture.Start(pc.Engine())));
        Assert.True(pc.Store.IsEmpty);
        Assert.Equal(AwakeMode.None, pc.Power.Awake);
    }

    [Fact]
    public void FailedStartKeepsItsRecordUntilARelaunchRestoresIt()
    {
        pc.Power.AwakeFails = true;
        pc.Power.OnWrite = (_, action) => (action != LidAction.DoNothing, action == LidAction.DoNothing);
        Assert.Equal(LidddddError.LidSettingWriteFailed, Fixture.ErrorOf(() => Fixture.Start(pc.Engine())));
        Assert.Equal(Fixture.Off, pc.Power.Setting);
        Assert.Equal(StopReason.StartFailed, pc.Store.Record?.PendingStopReason);

        pc.Power.OnWrite = (_, _) => (false, true);
        pc.Engine().RecoverAtLaunch();
        Assert.Equal(Fixture.BothSleep, pc.Power.Setting);
        Assert.Equal(StopReason.StartFailed, pc.Store.LastStop?.Reason);
        Assert.True(pc.Store.IsEmpty);
    }

    [Fact]
    public void AwakeFailureRollsBackEvenWhenRestoreWritesReportAnError()
    {
        pc.Power.AwakeFails = true;
        pc.Power.OnWrite = (_, action) => (action != LidAction.DoNothing, true);
        Assert.Equal(LidddddError.StayAwakeFailed, Fixture.ErrorOf(() => Fixture.Start(pc.Engine())));
        Assert.Equal(Fixture.BothSleep, pc.Power.Setting);
        Assert.True(pc.Store.IsEmpty);
    }

    [Fact]
    public void StartForgetsTheLastStop()
    {
        pc.Store.LastStop = new StopEvent(StopReason.Expired, pc.Clock.Now);
        var engine = pc.Engine();
        Assert.Equal(StopReason.Expired, engine.GetStatus().LastStopReason);
        Fixture.Start(engine);
        Assert.Null(engine.GetStatus().LastStopReason);
        Assert.Null(pc.Store.LastStop);
    }

    // Stop

    [Fact]
    public void StopSavesTheReasonThenRestoresThenClearsThenStopsWatching()
    {
        var engine = pc.Started();
        pc.Power.IsLidClosed = true;
        engine.Stop();
        Assert.Equal(
            [
                "save pending User", "write AC Sleep", "write Battery Sleep", "write sleep AC 1800",
                "write sleep Battery 600", "awake None", "clear", "watchdog stop",
            ],
            pc.Log);
        var status = engine.GetStatus();
        Assert.Equal(SessionState.Off, status.State);
        Assert.Null(status.Remaining);
        Assert.Equal(StopReason.User, status.LastStopReason);
        Assert.False(engine.NeedsSafetyChecks);
    }

    [Theory]
    [InlineData(LidAction.Hibernate, LidAction.Sleep)]
    [InlineData(LidAction.DoNothing, LidAction.ShutDown)]
    [InlineData(LidAction.Sleep, LidAction.DoNothing)]
    public void DifferentOriginalsComeBackAsTheyWere(LidAction ac, LidAction battery)
    {
        pc.Power.Setting = new(ac, battery);
        var engine = pc.Started();
        Assert.Equal(Fixture.Off, pc.Power.Setting);
        engine.CheckSafety();
        Assert.Equal(SessionState.On, engine.GetStatus().State);
        engine.Stop();
        Assert.Equal(new LidSetting(ac, battery), pc.Power.Setting);
        Assert.True(pc.Store.IsEmpty);
    }

    [Fact]
    public void FailedRestoreKeepsTheRecordAndIsRetriedByTheNextCheck()
    {
        var engine = pc.Started();
        pc.Power.OnWrite = (source, _) => source == PowerSource.AC ? (true, false) : (false, true);
        Assert.Equal(LidddddError.LidSettingWriteFailed, Fixture.ErrorOf(engine.Stop));
        Assert.Equal(new LidSetting(LidAction.DoNothing, LidAction.Sleep), pc.Power.Setting);
        Assert.Equal(StopReason.User, pc.Store.Record?.PendingStopReason);
        Assert.Equal(AwakeMode.System, pc.Power.Awake);
        Assert.DoesNotContain("watchdog stop", pc.Log);
        Assert.True(engine.NeedsSafetyChecks);

        engine.CheckSafety();
        Assert.False(pc.Store.IsEmpty);

        pc.Power.OnWrite = (_, _) => (false, true);
        engine.CheckSafety();
        Assert.Equal(Fixture.BothSleep, pc.Power.Setting);
        Assert.Equal(AwakeMode.None, pc.Power.Awake);
        Assert.True(pc.Store.IsEmpty);
        Assert.Equal(StopReason.User, engine.GetStatus().LastStopReason);
    }

    [Fact]
    public void UnknownReadBackKeepsTheRecordAndStaysAwakeUntilRetry()
    {
        var engine = pc.Started();
        pc.Power.ReadsFail = true;
        Assert.Equal(LidddddError.LidSettingUnreadable, Fixture.ErrorOf(engine.Stop));
        Assert.Equal(StopReason.User, pc.Store.Record?.PendingStopReason);
        Assert.Equal(AwakeMode.System, pc.Power.Awake);

        pc.Power.ReadsFail = false;
        engine.CheckSafety();
        Assert.Equal(AwakeMode.None, pc.Power.Awake);
        Assert.True(pc.Store.IsEmpty);
    }

    [Fact]
    public void FailedClearDoesNotRestoreOrRunTheLidActionTwice()
    {
        var engine = pc.Started();
        pc.Power.IsLidClosed = true;
        pc.Store.ClearsFail = true;
        pc.Clock.TickSeconds = 1_000;
        engine.CheckSafety();
        Assert.Equal(AwakeMode.None, pc.Power.Awake);
        Assert.Equal("execute Sleep", pc.Log[^1]);
        Assert.DoesNotContain("watchdog stop", pc.Log);

        pc.Log.Clear();
        pc.Store.ClearsFail = false;
        pc.Power.Setting = Fixture.Off;
        engine.CheckSafety();
        Assert.Equal(["clear", "watchdog stop"], pc.Log);
        Assert.Equal(SessionState.AlreadyOff, engine.GetStatus().State);
    }

    [Fact]
    public void FailedSaveOfTheReasonDoesNotPreventRestoring()
    {
        var engine = pc.Started();
        pc.Store.SavesFail = true;
        engine.Stop();
        Assert.Equal(Fixture.BothSleep, pc.Power.Setting);
        Assert.True(pc.Store.IsEmpty);
    }

    [Fact]
    public void StopWithoutASessionDoesNothing()
    {
        pc.Power.Setting = Fixture.Off;
        var engine = pc.Engine();
        engine.Stop();
        Assert.Empty(pc.Log);
        Assert.Equal(SessionState.AlreadyOff, engine.GetStatus().State);
    }

    // Safety checks

    public static TheoryData<StopReason> AutomaticReasons =>
    [
        StopReason.Expired, StopReason.BatteryFloor, StopReason.BatteryUnavailable,
        StopReason.ThermalSerious, StopReason.TemperatureLimit,
    ];

    private void Trigger(SessionEngine engine, StopReason reason)
    {
        switch (reason)
        {
            case StopReason.Expired:
                pc.Clock.TickSeconds = 1_000;
                break;
            case StopReason.BatteryFloor:
                pc.Power.Battery = pc.Power.Battery with { Percent = 20 };
                break;
            case StopReason.BatteryUnavailable:
                pc.Power.Battery = pc.Power.Battery with { Percent = null };
                engine.CheckSafety();
                engine.CheckSafety();
                // Reading the status does not count as a check.
                engine.GetStatus();
                Assert.Null(pc.Store.Record?.PendingStopReason);
                break;
            case StopReason.ThermalSerious:
                pc.Power.Thermal = new(null, true, true);
                engine.CheckSafety();
                Assert.Null(pc.Store.Record?.PendingStopReason);
                pc.Clock.TickSeconds += 15;
                break;
            case StopReason.TemperatureLimit:
                pc.Power.Thermal = new(90, false, true);
                break;
        }
        engine.CheckSafety();
    }

    [Theory]
    [MemberData(nameof(AutomaticReasons))]
    public void AutomaticStopRestoresAndRunsTheOriginalActionIfTheLidIsClosed(StopReason reason)
    {
        pc.Power.Setting = new(LidAction.Sleep, LidAction.Hibernate);
        pc.Power.IsLidClosed = true;
        var engine = pc.Started();
        Trigger(engine, reason);

        Assert.Equal(
            [
                $"save pending {reason}", "write AC Sleep", "write Battery Hibernate",
                "write sleep AC 1800", "write sleep Battery 600", "awake None", "clear", "watchdog stop", "execute Hibernate",
            ],
            pc.Log);
        Assert.Equal(reason, engine.GetStatus().LastStopReason);
        Assert.Equal(reason, pc.Store.LastStop?.Reason);
        Assert.Equal(SessionState.Off, engine.GetStatus().State);
    }

    [Theory]
    [MemberData(nameof(AutomaticReasons))]
    public void AutomaticStopLatchesWhileTheSettingCannotBeRead(StopReason reason)
    {
        var engine = pc.Started();
        pc.Power.ReadsFail = true;
        Trigger(engine, reason);
        Assert.Equal(reason, pc.Store.Record?.PendingStopReason);
        // It still tries to restore, although it cannot confirm it.
        Assert.Contains("write AC Sleep", pc.Log);
        Assert.Contains("write Battery Sleep", pc.Log);
        Assert.Equal(Fixture.BothSleep, pc.Power.Setting);
    }

    [Theory]
    [InlineData(PowerSource.AC, LidAction.Sleep, LidAction.Hibernate, "execute Sleep")]
    [InlineData(PowerSource.Battery, LidAction.Sleep, LidAction.ShutDown, "execute ShutDown")]
    [InlineData(PowerSource.AC, LidAction.DoNothing, LidAction.Sleep, null)]
    [InlineData(PowerSource.Battery, LidAction.Sleep, LidAction.DoNothing, null)]
    public void TheActionIsTheOneForThePowerSourceAtTheStop(
        PowerSource source, LidAction ac, LidAction battery, string? expected)
    {
        pc.Power.Setting = new(ac, battery);
        var engine = pc.Started();
        pc.Power.IsLidClosed = true;
        pc.Power.Battery = new(true, 80, source);
        pc.Clock.TickSeconds = 1_000;
        engine.CheckSafety();
        Assert.Equal(expected, pc.Log.SingleOrDefault(entry => entry.StartsWith("execute")));
    }

    [Fact]
    public void AnOpenLidRunsNoAction()
    {
        var engine = pc.Started();
        pc.Clock.TickSeconds = 1_000;
        engine.CheckSafety();
        Assert.DoesNotContain(pc.Log, entry => entry.StartsWith("execute"));
    }

    [Fact]
    public void TheActionWaitsForADelayedRestore()
    {
        var engine = pc.Started();
        pc.Power.IsLidClosed = true;
        pc.Power.OnWrite = (_, _) => (true, false);
        pc.Clock.TickSeconds = 1_000;
        engine.CheckSafety();
        Assert.DoesNotContain("execute Sleep", pc.Log);

        pc.Power.OnWrite = (_, _) => (false, true);
        engine.CheckSafety();
        Assert.Equal("execute Sleep", pc.Log[^1]);
    }

    [Fact]
    public void OneFailedBatteryReadIsForgotten()
    {
        var engine = pc.Started();
        var readable = pc.Power.Battery;
        for (var i = 0; i < 3; i++)
        {
            pc.Power.Battery = readable with { Percent = null };
            engine.CheckSafety();
            engine.CheckSafety();
            pc.Power.Battery = readable;
            engine.CheckSafety();
        }
        Assert.Equal(SessionState.On, engine.GetStatus().State);
    }

    [Fact]
    public void OneThrottlingReadingIsForgotten()
    {
        var engine = pc.Started();
        foreach (var isThrottling in new[] { true, false, true, false })
        {
            pc.Power.Thermal = new(50, isThrottling, true);
            pc.Clock.TickSeconds += 15;
            engine.CheckSafety();
        }
        Assert.Equal(SessionState.On, engine.GetStatus().State);
    }

    [Fact]
    public void ASessionStartedWhileThrottlingStopsAtTheSecondCheck()
    {
        pc.Power.Thermal = new(50, true, true);
        var engine = pc.Started();
        pc.Clock.TickSeconds += 5;
        engine.CheckSafety();
        Assert.Equal(SessionState.On, engine.GetStatus().State);
        pc.Clock.TickSeconds += 15;
        engine.CheckSafety();
        Assert.Equal(StopReason.ThermalSerious, engine.GetStatus().LastStopReason);

        // The next session counts from zero.
        Fixture.Start(engine);
        pc.Clock.TickSeconds += 15;
        engine.CheckSafety();
        Assert.Equal(SessionState.On, engine.GetStatus().State);
    }

    [Fact]
    public void ABatteryThatDisappearsCountsAsUnreadable()
    {
        var engine = pc.Started();
        pc.Power.Battery = new(false, null, PowerSource.AC);
        for (var i = 0; i < 3; i++) engine.CheckSafety();
        Assert.Equal(StopReason.BatteryUnavailable, engine.GetStatus().LastStopReason);
    }

    [Fact]
    public void ALostAwakeRequestStopsTheSession()
    {
        var engine = pc.Started();
        pc.Power.IsLidClosed = true;
        pc.Power.AwakeFails = true;
        engine.CheckSafety();
        Assert.Equal(Fixture.BothSleep, pc.Power.Setting);
        Assert.Equal(StopReason.StartFailed, engine.GetStatus().LastStopReason);
        Assert.DoesNotContain(pc.Log, entry => entry.StartsWith("execute"));
    }

    [Fact]
    public void RemainingTimeIncludesTimeAsleep()
    {
        var engine = pc.Started();
        pc.Clock.TickSeconds += 600;
        engine.CheckSafety();
        Assert.Equal(TimeSpan.FromSeconds(300), engine.GetStatus().Remaining);
        pc.Clock.TickSeconds += 301;
        Assert.Equal(TimeSpan.Zero, engine.GetStatus().Remaining);
        engine.CheckSafety();
        Assert.Equal(StopReason.Expired, engine.GetStatus().LastStopReason);
    }

    // Outside changes

    [Theory]
    [InlineData(LidAction.ShutDown, LidAction.DoNothing, LidAction.ShutDown, LidAction.Hibernate)]
    [InlineData(LidAction.DoNothing, LidAction.ShutDown, LidAction.Sleep, LidAction.ShutDown)]
    [InlineData(LidAction.ShutDown, LidAction.ShutDown, LidAction.ShutDown, LidAction.ShutDown)]
    public void AnOutsideChangeStopsAndRestoresOnlyTheValuesStillOurs(
        LidAction changedAC, LidAction changedBattery, LidAction finalAC, LidAction finalBattery)
    {
        pc.Power.Setting = new(LidAction.Sleep, LidAction.Hibernate);
        var engine = pc.Started();
        pc.Power.IsLidClosed = true;
        pc.Power.Setting = new(changedAC, changedBattery);
        engine.CheckSafety();
        Assert.Equal(new LidSetting(finalAC, finalBattery), pc.Power.Setting);
        Assert.Equal(StopReason.SleepSettingChanged, engine.GetStatus().LastStopReason);
        Assert.DoesNotContain(pc.Log, entry => entry.StartsWith("execute"));
        Assert.True(pc.Store.IsEmpty);
    }

    [Fact]
    public void ARetryAfterAnOutsideChangeWritesNothingWhileTheSettingCannotBeRead()
    {
        var engine = pc.Started();
        pc.Power.Setting = new(LidAction.ShutDown, LidAction.DoNothing);
        pc.Power.OnWrite = (_, _) => (true, false);
        engine.CheckSafety();
        Assert.Equal(StopReason.SleepSettingChanged, pc.Store.Record?.PendingStopReason);

        pc.Power.OnWrite = (_, _) => (false, true);
        pc.Power.ReadsFail = true;
        pc.Log.Clear();
        engine.CheckSafety();
        Assert.Empty(pc.Log);

        pc.Power.ReadsFail = false;
        engine.CheckSafety();
        Assert.Equal(new LidSetting(LidAction.ShutDown, LidAction.Sleep), pc.Power.Setting);
        Assert.True(pc.Store.IsEmpty);
    }

    [Fact]
    public void AnOutsideChangeJustBeforeAUserStopIsKept()
    {
        var engine = pc.Started();
        pc.Power.Setting = new(LidAction.ShutDown, LidAction.DoNothing);
        engine.Stop();
        Assert.Equal(new LidSetting(LidAction.ShutDown, LidAction.Sleep), pc.Power.Setting);
    }

    [Fact]
    public void ReadingTheStatusStopsAfterAnOutsideChange()
    {
        var engine = pc.Started();
        pc.Power.Setting = Fixture.BothSleep;
        var status = engine.GetStatus();
        Assert.Equal(SessionState.Off, status.State);
        Assert.Equal(StopReason.SleepSettingChanged, status.LastStopReason);
        Assert.Equal(AwakeMode.None, pc.Power.Awake);
        Assert.Equal(["write sleep AC 1800", "write sleep Battery 600"], pc.Log.Where(entry => entry.StartsWith("write")));
    }

    [Fact]
    public void ANewPowerPlanStopsTheSessionAndTheOldPlanIsRestored()
    {
        var other = new LidSetting(LidAction.Hibernate, LidAction.Hibernate);
        pc.Power.Plans["performance"] = other;
        var engine = pc.Started();
        pc.Power.ActivePowerPlan = "performance";
        engine.CheckSafety();
        Assert.Equal(StopReason.SleepSettingChanged, engine.GetStatus().LastStopReason);
        Assert.Equal(Fixture.BothSleep, pc.Power.Setting);
        Assert.Equal(other, pc.Power.Plans["performance"]);
    }

    [Fact]
    public void ADeletedPowerPlanDoesNotBlockTheStop()
    {
        pc.Power.Plans["performance"] = Fixture.BothSleep;
        var engine = pc.Started();
        pc.Power.ActivePowerPlan = "performance";
        pc.Power.Plans.Remove(Fixture.Plan);
        engine.CheckSafety();
        Assert.Equal(SessionState.Off, engine.GetStatus().State);
        Assert.True(pc.Store.IsEmpty);
    }

    // Sleep timeout

    [Theory]
    [InlineData(0u, 600u, "Battery 0", "Battery 600")]
    [InlineData(1800u, 0u, "AC 0", "AC 1800")]
    [InlineData(0u, 0u, null, null)]
    public void ATimeoutThatWasNeverIsNotWritten(uint ac, uint battery, string? off, string? restored)
    {
        pc.Power.Sleep = new(ac, battery);
        var engine = pc.Engine();
        Fixture.Start(engine);
        Assert.Equal(Fixture.Never, pc.Power.Sleep);
        Assert.Equal(off, SleepWrite());
        engine.CheckSafety();
        Assert.Equal(SessionState.On, engine.GetStatus().State);

        pc.Log.Clear();
        engine.Stop();
        Assert.Equal(new SleepTimeout(ac, battery), pc.Power.Sleep);
        Assert.Equal(restored, SleepWrite());

        string? SleepWrite() =>
            pc.Log.SingleOrDefault(entry => entry.StartsWith("write sleep "))?["write sleep ".Length..];
    }

    [Theory]
    [InlineData(900u, 0u, 900u, 600u)]
    [InlineData(0u, 900u, 1800u, 900u)]
    public void AnOutsideChangeOfTheTimeoutStopsAndRestoresTheRest(
        uint changedAC, uint changedBattery, uint finalAC, uint finalBattery)
    {
        foreach (var viaStatus in new[] { false, true })
        {
            var pc = new Fixture();
            var engine = pc.Started();
            pc.Power.IsLidClosed = true;
            pc.Power.Sleep = new(changedAC, changedBattery);
            if (!viaStatus) engine.CheckSafety();
            var status = engine.GetStatus();
            Assert.Equal(SessionState.Off, status.State);
            Assert.Equal(StopReason.SleepSettingChanged, status.LastStopReason);
            Assert.Equal(new SleepTimeout(finalAC, finalBattery), pc.Power.Sleep);
            Assert.Equal(Fixture.BothSleep, pc.Power.Setting);
            Assert.DoesNotContain(pc.Log, entry => entry.StartsWith("execute"));
        }
    }

    [Fact]
    public void AFailedTimeoutWriteRollsBackTheLidSetting()
    {
        pc.Power.SleepWritesFail = true;
        Assert.Equal(LidddddError.SleepTimeoutWriteFailed, Fixture.ErrorOf(() => Fixture.Start(pc.Engine())));
        Assert.Equal(Fixture.BothSleep, pc.Power.Setting);
        Assert.Equal(AwakeMode.None, pc.Power.Awake);
        Assert.True(pc.Store.IsEmpty);
    }

    [Fact]
    public void AFailedTimeoutRestoreIsRetriedWhileTheLidSettingIsAlreadyBack()
    {
        var engine = pc.Started();
        pc.Power.SleepWritesFail = true;
        Assert.Equal(LidddddError.SleepTimeoutWriteFailed, Fixture.ErrorOf(engine.Stop));
        Assert.Equal(Fixture.BothSleep, pc.Power.Setting);
        Assert.Equal(AwakeMode.System, pc.Power.Awake);
        Assert.Equal(StopReason.User, pc.Store.Record?.PendingStopReason);

        pc.Power.SleepWritesFail = false;
        engine.CheckSafety();
        Assert.Equal(Fixture.Timeouts, pc.Power.Sleep);
        Assert.True(pc.Store.IsEmpty);
    }

    [Fact]
    public void AFailedLidRestoreStillRestoresTheTimeout()
    {
        var engine = pc.Started();
        pc.Power.OnWrite = (_, _) => (true, false);
        Assert.Equal(LidddddError.LidSettingWriteFailed, Fixture.ErrorOf(engine.Stop));
        Assert.Equal(Fixture.Timeouts, pc.Power.Sleep);
    }

    [Fact]
    public void RecoveryRestoresTheTimeoutsThatAreStillNever()
    {
        pc.Started();
        pc.Power.Sleep = new(0, 60);
        Assert.Equal(StopReason.AppClosed, SessionRecovery.Recover(pc.Store, pc.Power, pc.Clock)?.Reason);
        Assert.Equal(new SleepTimeout(1800, 60), pc.Power.Sleep);
        Assert.Equal(Fixture.BothSleep, pc.Power.Setting);
    }

    // Already off

    [Fact]
    public void RestoreNormalLidActionSetsBothToSleep()
    {
        pc.Power.Setting = Fixture.Off;
        pc.Store.LastStop = new StopEvent(StopReason.StateCorrupted, pc.Clock.Now);
        var engine = pc.Engine();
        Assert.Equal(SessionState.AlreadyOff, engine.GetStatus().State);

        pc.Power.OnWrite = (_, _) => (true, false);
        Assert.Equal(LidddddError.LidSettingWriteFailed, Fixture.ErrorOf(engine.RestoreNormalLidAction));
        Assert.Equal(SessionState.AlreadyOff, engine.GetStatus().State);

        pc.Power.OnWrite = (_, _) => (false, true);
        pc.Power.Sleep = Fixture.Never;
        engine.RestoreNormalLidAction();
        Assert.Equal(Fixture.BothSleep, pc.Power.Setting);
        Assert.Equal(Fixture.Never, pc.Power.Sleep);
        Assert.Equal(SessionState.Off, engine.GetStatus().State);
        Assert.Null(engine.GetStatus().LastStopReason);
    }

    [Fact]
    public void RestoreNormalLidActionLeavesOtherSettingsAndSessionsAlone()
    {
        var mixed = new LidSetting(LidAction.DoNothing, LidAction.Hibernate);
        pc.Power.Setting = mixed;
        var engine = pc.Engine();
        engine.RestoreNormalLidAction();
        Assert.Equal(mixed, pc.Power.Setting);
        Assert.Empty(pc.Log);

        Fixture.Start(engine);
        Assert.Equal(LidddddError.StopSessionFirst, Fixture.ErrorOf(engine.RestoreNormalLidAction));
        Assert.Equal(Fixture.Off, pc.Power.Setting);
    }

    [Fact]
    public void AnUnreadableSettingIsUnknownWhileOffButNotDuringASession()
    {
        var engine = pc.Engine();
        pc.Power.ReadsFail = true;
        Assert.Equal(SessionState.Unknown, engine.GetStatus().State);
        pc.Power.ReadsFail = false;
        Fixture.Start(engine);
        pc.Power.ReadsFail = true;
        engine.CheckSafety();
        Assert.Equal(SessionState.On, engine.GetStatus().State);
    }

    // Desktop and battery

    [Theory]
    [InlineData(false, AwakeMode.System)]
    [InlineData(true, AwakeMode.SystemAndDisplay)]
    public void ADesktopSessionOnlyRequestsStayAwake(bool keepDisplayOn, AwakeMode expected)
    {
        pc.Power.HasLid = false;
        pc.Power.Battery = new(false, null, PowerSource.AC);
        pc.Power.Setting = Fixture.Off;
        var engine = pc.Engine();
        Assert.Equal(SessionState.Off, engine.GetStatus().State);
        Fixture.Start(engine, keepDisplayOn: keepDisplayOn);
        Assert.Equal(["save", $"awake {expected}"], pc.Log);
        Assert.Equal(keepDisplayOn, engine.GetStatus().KeepsDisplayOn);

        for (var i = 0; i < 4; i++) engine.CheckSafety();
        var status = engine.GetStatus();
        Assert.Equal(SessionState.On, status.State);
        Assert.Equal(SessionMode.Desktop, status.Mode);
        Assert.False(status.HasBattery);
        Assert.Null(status.BatteryFloor);

        pc.Log.Clear();
        pc.Clock.TickSeconds = 1_000;
        engine.CheckSafety();
        Assert.Equal(["save pending Expired", "awake None", "clear"], pc.Log);
        Assert.False(engine.GetStatus().KeepsDisplayOn);
    }

    [Fact]
    public void ALaptopIgnoresKeepDisplayOn()
    {
        var engine = pc.Started(keepDisplayOn: true);
        Assert.Equal(AwakeMode.System, pc.Power.Awake);
        Assert.False(engine.GetStatus().KeepsDisplayOn);
        Assert.False(pc.Store.Record?.KeepDisplayOn);
    }

    [Fact]
    public void APCWithABatteryButNoLidStillStopsAtTheFloor()
    {
        pc.Power.HasLid = false;
        var engine = pc.Started();
        pc.Power.Battery = pc.Power.Battery with { Percent = 20 };
        engine.CheckSafety();
        Assert.Equal(StopReason.BatteryFloor, engine.GetStatus().LastStopReason);
    }

    // Recovery

    [Theory]
    [InlineData(500, StopReason.AppClosed)]
    [InlineData(5_000, StopReason.AppClosed)]
    [InlineData(99, StopReason.Rebooted)]
    public void ALeftoverRecordRestoresTheSetting(double tick, StopReason expected)
    {
        pc.Store.Session = new SessionLoad.Stored(Fixture.Record(new(LidAction.Hibernate, LidAction.Sleep)));
        pc.Power.Setting = Fixture.Off;
        pc.Power.IsLidClosed = true;
        pc.Clock.TickSeconds = tick;
        var engine = pc.Engine();
        engine.RecoverAtLaunch();
        Assert.Equal(
            [$"save pending {expected}", "write AC Hibernate", "write Battery Sleep", "clear"], pc.Log);
        var status = engine.GetStatus();
        Assert.Equal(SessionState.Off, status.State);
        Assert.Equal(expected, status.LastStopReason);
        Assert.False(engine.NeedsSafetyChecks);
    }

    [Fact]
    public void RecoveryKeepsAPendingReasonAndItsFloor()
    {
        pc.Store.Session = new SessionLoad.Stored(
            Fixture.Record() with { BatteryFloor = 30, PendingStopReason = StopReason.BatteryFloor });
        pc.Power.Setting = Fixture.Off;
        var status = pc.Engine().GetStatus();
        Assert.Equal(StopReason.BatteryFloor, status.LastStopReason);
        Assert.Equal(30, status.LastStopBatteryFloor);
    }

    [Fact]
    public void RecoveryLeavesValuesSomeoneElseSet()
    {
        pc.Store.Session = new SessionLoad.Stored(Fixture.Record());
        pc.Power.Setting = new(LidAction.ShutDown, LidAction.DoNothing);
        pc.Engine().RecoverAtLaunch();
        Assert.Equal(new LidSetting(LidAction.ShutDown, LidAction.Sleep), pc.Power.Setting);
    }

    [Fact]
    public void ACorruptRecordIsClearedWithoutChangingTheSetting()
    {
        pc.Store.Session = new SessionLoad.Corrupt();
        pc.Power.Setting = Fixture.Off;
        var engine = pc.Engine();
        engine.RecoverAtLaunch();
        Assert.Equal(["clear"], pc.Log);
        var status = engine.GetStatus();
        Assert.Equal(SessionState.AlreadyOff, status.State);
        Assert.Equal(StopReason.StateCorrupted, status.LastStopReason);
    }

    [Fact]
    public void AnUnfinishedRecoveryBlocksStartAndIsRetried()
    {
        pc.Store.Session = new SessionLoad.Stored(Fixture.Record());
        pc.Power.Setting = Fixture.Off;
        pc.Power.ReadsFail = true;
        var engine = pc.Engine();
        Assert.Equal(LidddddError.LidSettingUnreadable, Fixture.ErrorOf(engine.RecoverAtLaunch));
        Assert.Equal(LidddddError.LidSettingUnreadable, Fixture.ErrorOf(() => Fixture.Start(engine)));
        Assert.DoesNotContain(pc.Log, entry => entry.StartsWith("write"));
        Assert.Equal(SessionState.Unknown, engine.GetStatus().State);
        Assert.True(engine.NeedsSafetyChecks);

        pc.Power.ReadsFail = false;
        engine.CheckSafety();
        Assert.Equal(Fixture.BothSleep, pc.Power.Setting);
        Assert.Equal(StopReason.AppClosed, engine.GetStatus().LastStopReason);
    }

    [Fact]
    public void AnInaccessibleStoreBlocksStartUntilItCanBeRead()
    {
        pc.Store.Inaccessible = true;
        var engine = pc.Engine();
        Assert.Equal(LidddddError.StoreInaccessible, Fixture.ErrorOf(() => Fixture.Start(engine)));
        Assert.Empty(pc.Log);
        pc.Store.Inaccessible = false;
        engine.CheckSafety();
        Fixture.Start(engine);
        Assert.Equal(SessionState.On, engine.GetStatus().State);
    }

    [Fact]
    public void TheWatchdogRecoversFromTheRecordAloneAndTheNextLaunchShowsWhy()
    {
        pc.Started();
        var stop = SessionRecovery.Recover(pc.Store, pc.Power, pc.Clock);
        Assert.Equal(StopReason.AppClosed, stop?.Reason);
        Assert.Equal(Fixture.BothSleep, pc.Power.Setting);
        Assert.Null(SessionRecovery.Recover(pc.Store, pc.Power, pc.Clock));

        var next = pc.Engine();
        next.RecoverAtLaunch();
        Assert.Equal(StopReason.AppClosed, next.GetStatus().LastStopReason);
    }

    [Fact]
    public void TheBatteryStopFloorSurvivesARelaunch()
    {
        var engine = pc.Started(batteryFloor: 30);
        pc.Power.Battery = pc.Power.Battery with { Percent = 29 };
        engine.CheckSafety();
        var status = pc.Engine().GetStatus();
        Assert.Equal(StopReason.BatteryFloor, status.LastStopReason);
        Assert.Equal(30, status.LastStopBatteryFloor);
    }

    // Shutdown

    [Theory]
    [InlineData(StopReason.User)]
    [InlineData(StopReason.AppExit)]
    public void ShutdownRestoresWithoutRunningTheLidActionAndLocksOutStart(StopReason reason)
    {
        var engine = pc.Started();
        pc.Power.IsLidClosed = true;
        engine.Shutdown(reason);
        Assert.Equal(Fixture.BothSleep, pc.Power.Setting);
        Assert.Equal(reason, pc.Store.LastStop?.Reason);
        Assert.Equal("watchdog stop", pc.Log[^1]);
        Assert.Equal(LidddddError.ShuttingDown, Fixture.ErrorOf(() => Fixture.Start(engine)));
        Assert.False(engine.NeedsSafetyChecks);
    }

    [Fact]
    public void AFailedShutdownLeavesARecordAndAWorkingEngine()
    {
        var engine = pc.Started();
        pc.Power.OnWrite = (_, _) => (true, false);
        Assert.Equal(LidddddError.LidSettingWriteFailed, Fixture.ErrorOf(() => engine.Shutdown(StopReason.AppExit)));
        Assert.Equal(StopReason.AppExit, pc.Store.Record?.PendingStopReason);
        Assert.DoesNotContain("watchdog stop", pc.Log);

        pc.Power.OnWrite = (_, _) => (false, true);
        engine.CheckSafety();
        Assert.Equal(Fixture.BothSleep, pc.Power.Setting);
        Fixture.Start(engine);
        Assert.Equal(SessionState.On, engine.GetStatus().State);
    }

    [Fact]
    public void ShutdownAcceptsOnlyExitReasons() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => pc.Engine().Shutdown(StopReason.Expired));
}
