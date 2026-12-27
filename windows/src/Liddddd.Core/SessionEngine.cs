namespace Liddddd.Core;

public enum SessionState
{
    Off,
    On,
    /// <summary>Closing the lid does nothing, and not because of Liddddd.</summary>
    AlreadyOff,
    /// <summary>The lid setting or the saved session cannot be read.</summary>
    Unknown,
}

public enum SessionMode
{
    Laptop,
    Desktop,
}

/// <param name="Remaining">Only set while on.</param>
/// <param name="KeepsDisplayOn">Of the running session, not the preference for the next one.</param>
/// <param name="BatteryFloor">The running session's floor. Null while off or without a battery.</param>
/// <param name="Thermal">As of the last start or safety check.</param>
public sealed record EngineStatus(
    SessionState State,
    SessionMode Mode,
    TimeSpan? Remaining,
    bool KeepsDisplayOn,
    bool HasBattery,
    int? BatteryPercent,
    int? BatteryFloor,
    ThermalReading Thermal,
    StopReason? LastStopReason,
    int? LastStopBatteryFloor);

/// <summary>
/// Owns the one session of this process. Any thread may call it. Operations that fail throw
/// <see cref="LidddddException"/>, and a stop that failed is retried by <see cref="CheckSafety"/>.
/// </summary>
public sealed class SessionEngine(IPowerControl power, ISessionStore store, IClock clock, IWatchdog watchdog)
{
    private readonly Lock gate = new();

    private bool recovered;
    private bool shutDown;
    private SessionRecord? session;
    // Progress of a stop that may take several attempts.
    private bool pendingReasonSaved;
    private bool settingsRestored;
    private BatteryMonitor batteryMonitor;
    private ThrottlingMonitor throttlingMonitor;
    private ThermalReading thermal = ThermalReading.Unavailable;
    private StopEvent? lastStop;

    /// <summary>
    /// Whether <see cref="CheckSafety"/> has work to do: a session is running or stopping, or
    /// recovery has not succeeded yet.
    /// </summary>
    public bool NeedsSafetyChecks
    {
        get { lock (gate) return !shutDown && (!recovered || session is not null); }
    }

    /// <summary>
    /// Undoes a session whose process died. Call it once at launch. If it throws, every other
    /// operation tries it again first.
    /// </summary>
    public void RecoverAtLaunch()
    {
        lock (gate) EnsureRecovered();
    }

    /// <param name="batteryFloor">Must be valid, but has no effect without a battery.</param>
    /// <param name="keepDisplayOn">Has no effect on a laptop.</param>
    public void Start(TimeSpan duration, int batteryFloor, bool keepDisplayOn)
    {
        lock (gate)
        {
            if (shutDown) throw new LidddddException(LidddddError.ShuttingDown);
            SessionPolicy.Validate(duration, batteryFloor);
            EnsureRecovered();
            if (session is not null) throw new LidddddException(LidddddError.SessionExists);

            var battery = power.ReadBattery();
            if (battery.HasBattery)
            {
                if (battery.Percent is not { } percent)
                    throw new LidddddException(LidddddError.BatteryUnavailable);
                if (percent <= batteryFloor) throw new LidddddException(LidddddError.BatteryAtFloor);
            }

            var original = power.HasLid ? ReadOriginalSettings() : null;

            thermal = power.ReadThermal();
            if (SessionPolicy.IsTooHot(thermal)) throw new LidddddException(LidddddError.TooHot);

            var now = clock.TickSeconds;
            var record = new SessionRecord(
                now,
                now + duration.TotalSeconds,
                battery.HasBattery ? batteryFloor : null,
                original,
                KeepDisplayOn: keepDisplayOn && original is null);
            session = record;
            pendingReasonSaved = false;
            settingsRestored = false;
            batteryMonitor = default;
            throttlingMonitor = default;
            try
            {
                LidddddException.Wrap(LidddddError.StoreInaccessible, () => store.Save(record));
                if (original is not null) TurnOffSleep(original);
                RequestAwake(record);
            }
            catch
            {
                StopSession(StopReason.StartFailed);
                throw;
            }

            lastStop = null;
            try { store.ClearLastStop(); } catch { }
        }
    }

    /// <summary>Stops the session because the user asked. Does nothing if there is none.</summary>
    public void Stop()
    {
        lock (gate)
        {
            EnsureRecovered();
            StopSession(StopReason.User);
        }
    }

    /// <summary>
    /// The periodic check. It stops the session if it has to, and retries a stop or a recovery that
    /// failed before. It never throws, because the next check tries again.
    /// </summary>
    public void CheckSafety()
    {
        lock (gate)
        {
            if (shutDown) return;
            try
            {
                EnsureRecovered();
                if (session is not { } record) return;
                if (StopReasonNow(record) is { } reason)
                {
                    StopSession(reason);
                    return;
                }
                try
                {
                    RequestAwake(record);
                }
                catch (LidddddException)
                {
                    StopSession(StopReason.StartFailed);
                }
            }
            catch (Exception)
            {
                // The session or the record is still there for the next check.
            }
        }
    }

    /// <summary>
    /// Makes the lid put the PC to sleep again when something other than Liddddd turned that off.
    /// Does nothing if closing the lid already does something.
    /// </summary>
    public void RestoreNormalLidAction()
    {
        lock (gate)
        {
            if (shutDown) throw new LidddddException(LidddddError.ShuttingDown);
            EnsureRecovered();
            if (session is not null) throw new LidddddException(LidddddError.StopSessionFirst);
            if (!power.HasLid) return;

            if (power.ActivePowerPlan is not { } plan || power.ReadLidSetting(plan) is not { } lid)
                throw new LidddddException(LidddddError.LidSettingUnreadable);
            if (!lid.IsOff) return;
            // The timeouts count as already 0 before, so they stay as they are.
            PlanSettings.Restore(
                power,
                new OriginalSettings(plan, new LidSetting(LidAction.Sleep, LidAction.Sleep), new SleepTimeout(0, 0)),
                writeIfUnreadable: false);
            lastStop = null;
            try { store.ClearLastStop(); } catch { }
        }
    }

    /// <summary>
    /// Stops the session before the process exits. After it succeeds no session can start. If it
    /// throws, the engine keeps working, so the user can still decide not to quit.
    /// </summary>
    /// <param name="reason"><see cref="StopReason.User"/> or <see cref="StopReason.AppExit"/>.</param>
    public void Shutdown(StopReason reason)
    {
        if (reason is not (StopReason.User or StopReason.AppExit))
            throw new ArgumentOutOfRangeException(nameof(reason));
        lock (gate)
        {
            if (shutDown) return;
            EnsureRecovered();
            StopSession(reason);
            shutDown = true;
        }
    }

    /// <summary>
    /// Reads the current state. As this shows the lid setting to the user, it also ends a session
    /// whose settings someone else changed, without waiting for the next safety check.
    /// </summary>
    public EngineStatus GetStatus()
    {
        lock (gate)
        {
            try
            {
                EnsureRecovered();
                if (session is { Original: not null } && !settingsRestored)
                {
                    var (lid, sleep) = ReadActiveSettings();
                    if (SessionPolicy.IsChanged(lid, sleep)) StopSession(StopReason.SleepSettingChanged);
                }
            }
            catch (Exception)
            {
                // The state below shows what is left, and the next check retries.
            }

            var battery = power.ReadBattery();
            var active = settingsRestored ? null : session;
            return new EngineStatus(
                active is not null ? SessionState.On : StateWhileOff(),
                power.HasLid ? SessionMode.Laptop : SessionMode.Desktop,
                active is null ? null : SessionPolicy.Remaining(active, clock.TickSeconds),
                active is { KeepDisplayOn: true },
                battery.HasBattery,
                battery.Percent,
                active?.BatteryFloor,
                thermal,
                lastStop?.Reason,
                lastStop?.BatteryFloor);
        }
    }

    private SessionState StateWhileOff()
    {
        if (!recovered) return SessionState.Unknown;
        if (!power.HasLid) return SessionState.Off;
        return ReadActiveSettings().Lid switch
        {
            null => SessionState.Unknown,
            { IsOff: true } => SessionState.AlreadyOff,
            _ => SessionState.Off,
        };
    }

    private void EnsureRecovered()
    {
        if (recovered) return;
        lastStop = SessionRecovery.Recover(store, power, clock);
        recovered = true;
        if (lastStop is null)
        {
            try { lastStop = store.LoadLastStop(); } catch { }
        }
    }

    /// <summary>The settings in effect now. Null for each one that cannot be read.</summary>
    private (LidSetting? Lid, SleepTimeout? Sleep) ReadActiveSettings() =>
        power.ActivePowerPlan is { } plan ? (power.ReadLidSetting(plan), power.ReadSleepTimeout(plan)) : (null, null);

    private OriginalSettings ReadOriginalSettings()
    {
        if (power.ActivePowerPlan is not { } plan || power.ReadLidSetting(plan) is not { } lid)
            throw new LidddddException(LidddddError.LidSettingUnreadable);
        if (lid.IsOff) throw new LidddddException(LidddddError.AlreadyOff);
        var sleep = power.ReadSleepTimeout(plan)
            ?? throw new LidddddException(LidddddError.SleepTimeoutUnreadable);
        return new OriginalSettings(plan, lid, sleep);
    }

    private void TurnOffSleep(OriginalSettings original)
    {
        LidddddException.Wrap(LidddddError.WatchdogFailed, watchdog.Start);
        PlanSettings.TurnOff(power, original);
        var (lid, sleep) = ReadActiveSettings();
        if (lid is not { IsOff: true }) throw new LidddddException(LidddddError.LidSettingUnconfirmed);
        if (sleep is not { IsNever: true }) throw new LidddddException(LidddddError.SleepTimeoutUnconfirmed);
    }

    private void RequestAwake(SessionRecord record) =>
        LidddddException.Wrap(LidddddError.StayAwakeFailed, () => power.SetAwakeMode(
            record.KeepDisplayOn ? AwakeMode.SystemAndDisplay : AwakeMode.System));

    private StopReason? StopReasonNow(SessionRecord record)
    {
        if (record.PendingStopReason is { } pending) return pending;
        var percent = power.ReadBattery().Percent;
        batteryMonitor.Observe(percent);
        thermal = power.ReadThermal();
        var tick = clock.TickSeconds;
        throttlingMonitor.Observe(thermal.IsThrottling, tick);
        var (lid, sleep) = record.Original is null ? (null, null) : ReadActiveSettings();
        return SessionPolicy.Evaluate(
            record, tick, percent, batteryMonitor, lid, sleep, thermal, throttlingMonitor);
    }

    // Each step that succeeded is remembered, so that a retry continues where the last attempt failed.
    private void StopSession(StopReason newReason)
    {
        if (session is not { } record) return;
        var reason = record.PendingStopReason ?? newReason;
        session = record = record with { PendingStopReason = reason };
        if (!pendingReasonSaved)
        {
            // If this fails, the record on disk still has the original settings. Restoring matters more.
            try
            {
                store.Save(record);
                pendingReasonSaved = true;
            }
            catch { }
        }

        var runsLidAction = false;
        if (!settingsRestored)
        {
            if (record.Original is { } original)
            {
                // After an outside change, an unreadable value may not be ours to overwrite.
                PlanSettings.Restore(
                    power, original, writeIfUnreadable: reason != StopReason.SleepSettingChanged);
            }
            power.SetAwakeMode(AwakeMode.None);
            settingsRestored = true;
            runsLidAction = SessionPolicy.RunsLidAction(reason);
        }

        try
        {
            LidddddException.Wrap(LidddddError.StoreInaccessible, store.Clear);
            if (record.Original is not null) watchdog.Stop();
            session = null;
            settingsRestored = false;
            lastStop = StopEvent.For(record, reason, clock.Now);
            try { store.SaveLastStop(lastStop); } catch { }
        }
        finally
        {
            // Last, because the PC may be asleep or off before this returns.
            if (runsLidAction) RunOriginalLidAction(record);
        }
    }

    private void RunOriginalLidAction(SessionRecord record)
    {
        if (record.Original is not { } original || !power.IsLidClosed) return;
        var action = original.Lid.For(power.ReadBattery().Source);
        if (action == LidAction.DoNothing) return;
        // The session is over and the PC can sleep when idle, so a failure needs no retry.
        try { power.ExecuteLidAction(action); } catch { }
    }
}
