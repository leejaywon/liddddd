using System.ComponentModel;
using System.Runtime.InteropServices;
using Liddddd.Core;

namespace Liddddd;

internal sealed unsafe class WindowsPower : IPowerControl
{
    private static readonly Guid ButtonsSubgroup = new("4f971e89-eebd-4455-a8de-9e59040e7347");
    private static readonly Guid LidCloseAction = new("5ca83367-6e45-459f-a27b-476b1d01c936");
    private static readonly Guid SleepSubgroup = new("238c9fa8-0aad-41ed-83f4-97be242c8f20");
    private static readonly Guid SleepAfter = new("29f6c1db-86da-48c5-9fdb-f2b67b1f44da");

    private readonly Native.SYSTEM_POWER_CAPABILITIES capabilities = ReadCapabilities();
    private readonly ThermalCounters thermal = new();
    private AwakeMode awakeMode;
    private nint awakeRequest;

    public bool HasLid => capabilities.LidPresent != 0 || Development.ForceLid;

    /// <summary>Kept up to date by the window that receives the lid notifications.</summary>
    public bool IsLidClosed { get; set; }

    /// <summary>The app's window, which turns the display off when that is how the PC sleeps.</summary>
    public nint Window { get; set; }

    public string? ActivePowerPlan
    {
        get
        {
            Guid* scheme;
            if (Native.PowerGetActiveScheme(0, &scheme) != 0) return null;
            var plan = scheme->ToString();
            Native.LocalFree(scheme);
            return plan;
        }
    }

    public bool PowerPlanExists(string powerPlan)
    {
        if (!Guid.TryParse(powerPlan, out var wanted)) return false;
        if (ActivePowerPlan == powerPlan) return true;
        for (uint index = 0; ; index++)
        {
            Guid plan;
            var size = (uint)sizeof(Guid);
            var error = Native.PowerEnumerate(0, null, null, Native.ACCESS_SCHEME, index, &plan, &size);
            if (error == Native.ERROR_NO_MORE_ITEMS) return false;
            if (error != 0 || plan == wanted) return true;
        }
    }

    public LidSetting? ReadLidSetting(string powerPlan) =>
        Read(powerPlan, ButtonsSubgroup, LidCloseAction) is var (onAC, onBattery)
        && Enum.IsDefined((LidAction)onAC) && Enum.IsDefined((LidAction)onBattery)
            ? new LidSetting((LidAction)onAC, (LidAction)onBattery) : null;

    public void WriteLidAction(string powerPlan, PowerSource source, LidAction action) =>
        Write(powerPlan, ButtonsSubgroup, LidCloseAction, source, (uint)action);

    public SleepTimeout? ReadSleepTimeout(string powerPlan) =>
        Read(powerPlan, SleepSubgroup, SleepAfter) is var (onAC, onBattery)
            ? new SleepTimeout(onAC, onBattery) : null;

    public void WriteSleepTimeout(string powerPlan, PowerSource source, uint seconds) =>
        Write(powerPlan, SleepSubgroup, SleepAfter, source, seconds);

    private static (uint OnAC, uint OnBattery)? Read(string powerPlan, Guid subgroup, Guid setting)
    {
        if (!Guid.TryParse(powerPlan, out var plan)) return null;
        uint onAC, onBattery;
        return Native.PowerReadACValueIndex(0, &plan, &subgroup, &setting, &onAC) == 0
            && Native.PowerReadDCValueIndex(0, &plan, &subgroup, &setting, &onBattery) == 0
            ? (onAC, onBattery) : null;
    }

    private void Write(string powerPlan, Guid subgroup, Guid setting, PowerSource source, uint value)
    {
        var plan = Guid.Parse(powerPlan);
        ThrowIfFailed(source == PowerSource.AC
            ? Native.PowerWriteACValueIndex(0, &plan, &subgroup, &setting, value)
            : Native.PowerWriteDCValueIndex(0, &plan, &subgroup, &setting, value));
        // A written value takes effect when its plan is activated, even if it already is active.
        if (ActivePowerPlan == powerPlan) ThrowIfFailed(Native.PowerSetActiveScheme(0, &plan));
    }

    public BatteryReading ReadBattery()
    {
        const byte unknown = 255, noBattery = 128;
        Native.SYSTEM_POWER_STATUS status;
        if (Native.GetSystemPowerStatus(&status) == 0) return new BatteryReading(true, null, PowerSource.AC);

        // Not knowing is not the same as having none. It blocks a start instead of skipping the floor.
        var hasBattery = status.BatteryFlag == unknown || (status.BatteryFlag & noBattery) == 0;
        return new BatteryReading(
            hasBattery,
            hasBattery && status.BatteryLifePercent <= 100 ? status.BatteryLifePercent : null,
            status.ACLineStatus == 0 ? PowerSource.Battery : PowerSource.AC);
    }

    public ThermalReading ReadThermal() => thermal.Read();

    /// <summary>Saves the first <see cref="ReadThermal"/> from being slow.</summary>
    public void PrepareThermal() => thermal.Prepare();

    public void SetAwakeMode(AwakeMode mode)
    {
        if (mode == awakeMode) return;
        // Closing the request also ends everything it asked for.
        if (awakeRequest != 0) _ = Native.CloseHandle(awakeRequest);
        awakeRequest = 0;
        awakeMode = AwakeMode.None;
        if (mode == AwakeMode.None) return;

        nint request;
        fixed (char* reason = "Liddddd is on")
        {
            var context = new Native.REASON_CONTEXT { Version = 0, Flags = 1, SimpleReasonString = reason };
            request = Native.PowerCreateRequest(&context);
        }
        if (request is 0 or -1) throw new Win32Exception();
        if (Native.PowerSetRequest(request, Native.PowerRequestSystemRequired) == 0
            || (mode == AwakeMode.SystemAndDisplay
                && Native.PowerSetRequest(request, Native.PowerRequestDisplayRequired) == 0))
        {
            var error = Marshal.GetLastPInvokeError();
            _ = Native.CloseHandle(request);
            throw new Win32Exception(error);
        }
        awakeRequest = request;
        awakeMode = mode;
    }

    // SetSuspendState returns only after the PC wakes up.
    public void ExecuteLidAction(LidAction action) =>
        new Thread(() => Execute(action)) { IsBackground = true }.Start();

    private void Execute(LidAction action)
    {
        EnableShutdownPrivilege();
        switch (action)
        {
            // A PC with Modern Standby has no S3. It sleeps when its display turns off.
            case LidAction.Sleep when capabilities is { AoAc: not 0, SystemS3: 0 }:
                const nint off = 2;
                _ = Native.PostMessageW(Window, Native.WM_SYSCOMMAND, Native.SC_MONITORPOWER, off);
                break;
            case LidAction.Sleep:
                _ = Native.SetSuspendState(hibernate: 0, force: 0, disableWakeEvents: 0);
                break;
            case LidAction.Hibernate:
                _ = Native.SetSuspendState(hibernate: 1, force: 0, disableWakeEvents: 0);
                break;
            case LidAction.ShutDown:
                // Closes apps that hang, but one with unsaved work can still stop the shutdown.
                _ = Native.ExitWindowsEx(
                    Native.EWX_POWEROFF | Native.EWX_HYBRID_SHUTDOWN | Native.EWX_FORCEIFHUNG,
                    Native.SHTDN_REASON_FLAG_PLANNED);
                break;
        }
    }

    private static void EnableShutdownPrivilege()
    {
        nint token;
        if (Native.OpenProcessToken(Native.GetCurrentProcess(), Native.TOKEN_ADJUST_PRIVILEGES, &token) == 0) return;
        var state = new Native.TOKEN_PRIVILEGES { PrivilegeCount = 1, Attributes = Native.SE_PRIVILEGE_ENABLED };
        if (Native.LookupPrivilegeValueW(null, "SeShutdownPrivilege", &state.LuidLow) != 0)
            _ = Native.AdjustTokenPrivileges(token, 0, &state, 0, 0, 0);
        _ = Native.CloseHandle(token);
    }

    private static Native.SYSTEM_POWER_CAPABILITIES ReadCapabilities()
    {
        Native.SYSTEM_POWER_CAPABILITIES result;
        var status = Native.CallNtPowerInformation(
            Native.SystemPowerCapabilities, 0, 0, &result, (uint)sizeof(Native.SYSTEM_POWER_CAPABILITIES));
        return status == 0 ? result : default;
    }

    private static void ThrowIfFailed(uint error)
    {
        if (error != 0) throw new Win32Exception((int)error);
    }
}
