namespace Liddddd.Core.Tests;

/// <summary>A PC with a lid and a battery, whose parts all log their effects to one list.</summary>
internal sealed class Fixture
{
    public const string Plan = "balanced";
    public static readonly LidSetting Off = new(LidAction.DoNothing, LidAction.DoNothing);
    public static readonly LidSetting BothSleep = new(LidAction.Sleep, LidAction.Sleep);

    public static readonly SleepTimeout Timeouts = new(1800, 600);
    public static readonly SleepTimeout Never = new(0, 0);

    public List<string> Log { get; } = [];
    public FakePower Power { get; }
    public FakeStore Store { get; }
    public FakeClock Clock { get; } = new();
    public FakeWatchdog Watchdog { get; }

    public Fixture()
    {
        Power = new FakePower(Log);
        Store = new FakeStore(Log);
        Watchdog = new FakeWatchdog(Log);
    }

    public SessionEngine Engine() => new(Power, Store, Clock, Watchdog);

    public SessionEngine Started(int batteryFloor = 20, bool keepDisplayOn = false)
    {
        var engine = Engine();
        Start(engine, batteryFloor, keepDisplayOn);
        Log.Clear();
        return engine;
    }

    public static void Start(SessionEngine engine, int batteryFloor = 20, bool keepDisplayOn = false) =>
        engine.Start(TimeSpan.FromMinutes(15), batteryFloor, keepDisplayOn);

    public static SessionRecord Record(LidSetting? original = null, double start = 100) =>
        new(start, start + 900, 20, new OriginalSettings(Plan, original ?? BothSleep, Timeouts), false);

    public static LidddddError ErrorOf(Action action) => Assert.Throws<LidddddException>(action).Error;
}

internal sealed class FakePower(List<string> log) : IPowerControl
{
    public Dictionary<string, LidSetting> Plans { get; } = new() { [Fixture.Plan] = Fixture.BothSleep };
    public LidSetting Setting
    {
        get => Plans[Fixture.Plan];
        set => Plans[Fixture.Plan] = value;
    }

    /// <summary>The same for every plan.</summary>
    public SleepTimeout Sleep { get; set; } = Fixture.Timeouts;

    public bool HasLid { get; set; } = true;
    public bool IsLidClosed { get; set; }
    public string? ActivePowerPlan { get; set; } = Fixture.Plan;
    public BatteryReading Battery { get; set; } = new(true, 80, PowerSource.Battery);
    public ThermalReading Thermal { get; set; } = new(50, false, true);
    public AwakeMode Awake { get; private set; }

    public bool ReadsFail { get; set; }
    public bool SleepReadsFail { get; set; }
    public bool SleepWritesFail { get; set; }
    public bool AwakeFails { get; set; }
    public bool IgnoreWrites { get; set; }
    /// <summary>Whether a write fails, and whether it changes the value anyway.</summary>
    public Func<PowerSource, LidAction, (bool Fails, bool Applies)> OnWrite { get; set; } = (_, _) => (false, true);

    public bool PowerPlanExists(string powerPlan) => Plans.ContainsKey(powerPlan);

    public LidSetting? ReadLidSetting(string powerPlan) => ReadsFail ? null : Plans.GetValueOrDefault(powerPlan);

    public void WriteLidAction(string powerPlan, PowerSource source, LidAction action)
    {
        log.Add($"write {source} {action}");
        var (fails, applies) = OnWrite(source, action);
        if (applies && !IgnoreWrites)
        {
            var old = Plans[powerPlan];
            Plans[powerPlan] = source == PowerSource.AC ? old with { OnAC = action } : old with { OnBattery = action };
        }
        if (fails) throw new InvalidOperationException("write");
    }

    public SleepTimeout? ReadSleepTimeout(string powerPlan) => ReadsFail || SleepReadsFail ? null : Sleep;

    public void WriteSleepTimeout(string powerPlan, PowerSource source, uint seconds)
    {
        log.Add($"write sleep {source} {seconds}");
        if (SleepWritesFail) throw new InvalidOperationException("write");
        if (!IgnoreWrites) Sleep = source == PowerSource.AC ? Sleep with { OnAC = seconds } : Sleep with { OnBattery = seconds };
    }

    public BatteryReading ReadBattery() => Battery;

    public ThermalReading ReadThermal() => Thermal;

    public void SetAwakeMode(AwakeMode mode)
    {
        if (AwakeFails && mode != AwakeMode.None) throw new InvalidOperationException("awake");
        if (Awake != mode) log.Add($"awake {mode}");
        Awake = mode;
    }

    public void ExecuteLidAction(LidAction action) => log.Add($"execute {action}");
}

internal sealed class FakeStore(List<string> log) : ISessionStore
{
    public SessionLoad Session { get; set; } = new SessionLoad.Missing();
    public StopEvent? LastStop { get; set; }
    public bool Inaccessible { get; set; }
    public bool SavesFail { get; set; }
    public bool ClearsFail { get; set; }

    public SessionRecord? Record => (Session as SessionLoad.Stored)?.Record;
    public bool IsEmpty => Session is SessionLoad.Missing;

    public SessionLoad Load() => Inaccessible ? throw new IOException() : Session;

    public void Save(SessionRecord record)
    {
        if (Inaccessible || SavesFail) throw new IOException();
        log.Add(record.PendingStopReason is { } reason ? $"save pending {reason}" : "save");
        Session = new SessionLoad.Stored(record);
    }

    public void Clear()
    {
        if (Inaccessible || ClearsFail) throw new IOException();
        log.Add("clear");
        Session = new SessionLoad.Missing();
    }

    public StopEvent? LoadLastStop() => LastStop;

    public void SaveLastStop(StopEvent stop) => LastStop = stop;

    public void ClearLastStop() => LastStop = null;
}

internal sealed class FakeClock : IClock
{
    public double TickSeconds { get; set; } = 100;
    public DateTimeOffset Now { get; set; } = new(2026, 1, 2, 15, 0, 0, TimeSpan.Zero);
}

internal sealed class FakeWatchdog(List<string> log) : IWatchdog
{
    public bool Fails { get; set; }

    public void Start()
    {
        if (Fails) throw new InvalidOperationException("watchdog");
        log.Add("watchdog start");
    }

    public void Stop() => log.Add("watchdog stop");
}
