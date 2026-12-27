using System.ComponentModel;
using System.Runtime.InteropServices;
using Liddddd.Core;

namespace Liddddd;

/// <summary>
/// The running app: a hidden window that receives everything, the tray icon and its menu. All of it
/// runs on the main thread. The caller must hold <see cref="SessionOwnership"/>.
/// </summary>
internal sealed unsafe class TrayApp
{
    private const string WindowClass = "Liddddd.Tray";

    private const uint TrayMessage = Native.WM_APP + 1;
    private const uint ShowMenuMessage = Native.WM_APP + 2;
    private const uint QuitMessage = Native.WM_APP + 3;

    private const nuint SafetyTimer = 1;
    private const nuint MenuTimer = 2;
    private const nuint IconTimer = 3;
    private const nuint OpenTimer = 4;
    private const uint MenuInterval = 15_000;
    private const uint IconDelay = 2_000;
    private const uint OpenDelay = 500;
    private const long IconClickTime = 1_000;

    private static readonly Guid LidSwitchState = new("ba3e0f4d-b817-4094-a2d1-d56379e6a0f3");
    private static readonly Guid PowerSourceState = new("5d3e9a59-e9d5-4b00-a6bd-ff34ff516548");

    private static TrayApp? current;

    private readonly WindowsPower power = new();
    private readonly WindowsClock clock = new();
    private readonly JsonPreferencesStore preferencesStore = new(AppData.Directory);
    private readonly SessionEngine engine;
    private readonly nint window;
    private readonly uint taskbarCreated = Native.RegisterWindowMessageW("TaskbarCreated");
    private readonly TrayIcon tray;
    private readonly PopupMenu menu;

    private Preferences preferences;
    private EngineStatus status;
    /// <summary>Why the last action failed. It stays until the menu has shown it.</summary>
    private string? error;
    /// <summary>Where a click closed the menu on the icon, and until when it still counts as that click.</summary>
    private (ScreenArea Icon, long Deadline)? closingClick;
    private bool isSafetyTimerOn;
    private bool opensMenu;
    private bool isExiting;

    /// <param name="opensMenu">Open the menu once the icon is there. Windows hides new icons, so this
    /// shows the user where the app is.</param>
    public TrayApp(bool opensMenu)
    {
        current = this;
        this.opensMenu = opensMenu;
        engine = new SessionEngine(power, new JsonSessionStore(AppData.Directory), clock, new Watchdog());
        preferences = preferencesStore.Load();
        window = CreateWindow();
        power.Window = window;
        power.PrepareThermal();
        tray = new TrayIcon(window, TrayMessage);
        menu = new PopupMenu(window, Choose, NoticeIconClick, MenuClosed);
        RegisterPowerSetting(LidSwitchState);
        RegisterPowerSetting(PowerSourceState);

        try
        {
            engine.RecoverAtLaunch();
        }
        catch (LidddddException e)
        {
            error = e.Message;
        }
        status = engine.GetStatus();
        Refresh();
    }

    public void Run()
    {
        Native.MSG message;
        while (Native.GetMessageW(&message, 0, 0, 0) > 0) _ = Native.DispatchMessageW(&message);
        tray.Remove();
    }

    // Requests from other processes

    public static bool IsRunning => Native.FindWindowW(WindowClass, null) != 0;

    /// <summary>Asks the running app to open its menu.</summary>
    /// <returns>False if no app is running.</returns>
    public static bool RequestMenu()
    {
        var target = Native.FindWindowW(WindowClass, null);
        if (target == 0) return false;
        uint processId;
        _ = Native.GetWindowThreadProcessId(target, &processId);
        // A menu needs the foreground, which only this process may give away now.
        _ = Native.AllowSetForegroundWindow(processId);
        return Native.PostMessageW(target, ShowMenuMessage, 0, 0) != 0;
    }

    /// <summary>Asks the running app to stop its session and exit.</summary>
    /// <returns>The app's process, or null if no app is running.</returns>
    public static ProcessWaitHandle? RequestQuit()
    {
        var target = Native.FindWindowW(WindowClass, null);
        if (target == 0) return null;
        uint processId;
        _ = Native.GetWindowThreadProcessId(target, &processId);
        var process = ProcessWaitHandle.Open(processId);
        _ = Native.PostMessageW(target, QuitMessage, 0, 0);
        return process;
    }

    // Window

    private static nint CreateWindow()
    {
        var instance = Native.GetModuleHandleW(null);
        fixed (char* className = WindowClass)
        {
            var windowClass = new Native.WNDCLASSEXW
            {
                cbSize = (uint)sizeof(Native.WNDCLASSEXW),
                lpfnWndProc = &WindowProcedure,
                hInstance = instance,
                lpszClassName = className,
            };
            if (Native.RegisterClassExW(&windowClass) == 0) throw new Win32Exception();
        }
        // Never shown. A message-only window would miss the broadcasts.
        var created = Native.CreateWindowExW(
            0, WindowClass, LidddddConstants.ProductName, 0, 0, 0, 0, 0, 0, 0, instance, 0);
        return created != 0 ? created : throw new Win32Exception();
    }

    private void RegisterPowerSetting(Guid setting) =>
        _ = Native.RegisterPowerSettingNotification(window, &setting, 0);

    [UnmanagedCallersOnly]
    private static nint WindowProcedure(nint window, uint message, nint wParam, nint lParam) =>
        // The first messages arrive while the constructor still creates the window.
        current is { } app && app.window == window && app.Handle(message, wParam, lParam) is { } result
            ? result : Native.DefWindowProcW(window, message, wParam, lParam);

    /// <returns>Null for the default handling.</returns>
    private nint? Handle(uint message, nint wParam, nint lParam)
    {
        if (message == taskbarCreated)
        {
            tray.Forget();
            Refresh();
            return 0;
        }

        switch (message)
        {
            case TrayMessage:
                // Version 4 sends the event in the low word, and the icon's position in wParam.
                if ((uint)(lParam & 0xFFFF) is Native.NIN_SELECT or Native.NIN_KEYSELECT or Native.WM_CONTEXTMENU)
                    ToggleMenu((short)(wParam & 0xFFFF), (short)((wParam >> 16) & 0xFFFF));
                return 0;

            case ShowMenuMessage:
                ShowMenuAtIcon();
                return 0;

            case QuitMessage:
                ExitNow();
                return 0;

            case Native.WM_TIMER:
                HandleTimer((nuint)wParam);
                return 0;

            case Native.WM_POWERBROADCAST:
                HandlePower(wParam, lParam);
                return 1;

            case Native.WM_SETTINGCHANGE:
                menu.UpdateTheme();
                Refresh();
                return null;

            case Native.WM_DISPLAYCHANGE:
                // The taskbar takes a moment to change its own scale.
                _ = Native.SetTimer(window, IconTimer, IconDelay, 0);
                return null;

            case Native.WM_QUERYENDSESSION:
                return 1;

            case Native.WM_ENDSESSION:
                if (wParam != 0) ExitNow();
                return 0;

            default:
                return null;
        }
    }

    private void HandleTimer(nuint id)
    {
        if (isExiting) return;
        switch (id)
        {
            case SafetyTimer:
                _ = Native.SetTimer(window, SafetyTimer, Milliseconds(LidddddConstants.SafetyCheckInterval), 0);
                engine.CheckSafety();
                break;
            case IconTimer:
                _ = Native.KillTimer(window, IconTimer);
                break;
            case OpenTimer:
                _ = Native.KillTimer(window, OpenTimer);
                ShowMenuAtIcon();
                return;
        }
        Refresh();
    }

    private void HandlePower(nint powerEvent, nint data)
    {
        if (powerEvent == Native.PBT_POWERSETTINGCHANGE)
        {
            var setting = (Native.POWERBROADCAST_SETTING*)data;
            if (setting->PowerSetting == LidSwitchState) power.IsLidClosed = setting->Data == 0;
        }
        else if (powerEvent != Native.PBT_APMRESUMEAUTOMATIC)
        {
            return;
        }
        if (isExiting) return;
        if (engine.NeedsSafetyChecks) engine.CheckSafety();
        Refresh();
    }

    // State

    /// <summary>Shows the current state everywhere: in the icon, its tooltip and an open menu.</summary>
    private void Refresh()
    {
        UpdateStatus();
        UpdateMenu();
    }

    private void UpdateMenu()
    {
        if (menu.IsOpen && !isExiting) menu.Update(MenuItems());
    }

    private void UpdateStatus()
    {
        if (isExiting) return;
        var wasOn = status.State == SessionState.On;
        status = engine.GetStatus();
        var isOn = status.State == SessionState.On;
        // A stop that failed has succeeded since.
        if (wasOn != isOn) error = null;

        if (!tray.Update(isOn, MenuText.Tooltip(Countdown, status.KeepsDisplayOn)))
        {
            _ = Native.SetTimer(window, IconTimer, IconDelay, 0);
        }
        else if (opensMenu)
        {
            // The taskbar needs a moment to place the icon.
            opensMenu = false;
            _ = Native.SetTimer(window, OpenTimer, OpenDelay, 0);
        }

        if (engine.NeedsSafetyChecks != isSafetyTimerOn)
        {
            isSafetyTimerOn = !isSafetyTimerOn;
            if (isSafetyTimerOn)
                _ = Native.SetTimer(window, SafetyTimer, Milliseconds(LidddddConstants.FirstSafetyCheckDelay), 0);
            else
                _ = Native.KillTimer(window, SafetyTimer);
        }
    }

    private string? Countdown =>
        status.Remaining is { } remaining ? MenuText.Countdown(remaining, clock.Now) : null;

    private IReadOnlyList<MenuItem> MenuItems() => MenuModel.Build(
        status, preferences, StartAtLogin.IsEnabled, error, Countdown,
        typeof(TrayApp).Assembly.GetName().Version!.ToString(3));

    // Menu

    private void ShowMenuAtIcon()
    {
        // Far outside means the bottom right corner, where the taskbar usually has its icons.
        var position = tray.Area() is { } icon
            ? new Native.POINT { X = (icon.Left + icon.Right) / 2, Y = (icon.Top + icon.Bottom) / 2 }
            : new Native.POINT
            {
                X = Native.GetSystemMetrics(Native.SM_CXSCREEN), Y = Native.GetSystemMetrics(Native.SM_CYSCREEN),
            };
        ShowMenu(position.X, position.Y);
    }

    private void ToggleMenu(int x, int y)
    {
        var hasClosedMenu = closingClick is { } click
            && Environment.TickCount64 < click.Deadline && click.Icon.Contains(x, y);
        closingClick = null;
        if (menu.IsOpen) menu.Close();
        else if (!hasClosedMenu) ShowMenu(x, y);
    }

    private void ShowMenu(int x, int y)
    {
        if (menu.IsOpen || isExiting) return;
        Refresh();
        menu.Open(MenuItems(), x, y);
        _ = Native.SetTimer(window, MenuTimer, MenuInterval, 0);
    }

    /// <summary>
    /// A click on the icon first takes the focus from the menu, which closes it. The icon reports the
    /// click only afterwards, and it must not open the menu again.
    /// </summary>
    private void NoticeIconClick()
    {
        var cursor = PopupMenu.CursorPosition();
        if (tray.Area() is { } icon && icon.Contains(cursor.X, cursor.Y))
            closingClick = (icon, Environment.TickCount64 + IconClickTime);
    }

    private void MenuClosed()
    {
        _ = Native.KillTimer(window, MenuTimer);
        error = null;
    }

    private void Choose(MenuItem item)
    {
        if (MenuBehavior.ClosesMenu(item.Id)) menu.Close();
        const string saveFailure = "Liddddd Couldn’t Save Your Choice";
        switch (item.Id)
        {
            case MenuItemId.Start:
                Perform("Liddddd Couldn’t Start", () => engine.Start(
                    preferences.Duration, preferences.BatteryFloor, preferences.KeepDisplayOn));
                break;
            case MenuItemId.Stop:
                Perform("Liddddd Couldn’t Stop", engine.Stop);
                break;
            case MenuItemId.RestoreLidAction:
                Perform("Liddddd Couldn’t Change the Lid Setting", engine.RestoreNormalLidAction);
                break;
            case MenuItemId.CheckAgain:
                engine.CheckSafety();
                Refresh();
                break;
            case MenuItemId.SelectDuration:
                Perform(saveFailure, () => Save(
                    preferences with { Duration = TimeSpan.FromMinutes((long)item.Value!.Value) }));
                break;
            case MenuItemId.SelectBatteryFloor:
                Perform(saveFailure, () => Save(preferences with { BatteryFloor = item.Value!.Value }));
                break;
            case MenuItemId.KeepDisplayOn:
                Perform(saveFailure, () => Save(preferences with { KeepDisplayOn = !item.Checked }));
                break;
            case MenuItemId.StartAtLogin:
                Perform(saveFailure, () => StartAtLogin.Set(!item.Checked));
                break;
            case MenuItemId.ViewOnGitHub:
                const int showNormal = 1;
                _ = Native.ShellExecuteW(window, null, LidddddConstants.RepositoryUrl, null, null, showNormal);
                break;
            case MenuItemId.QuitAndStop:
                if (Perform("Liddddd Couldn’t Stop", () => engine.Shutdown(StopReason.User))) ExitNow();
                break;
            case MenuItemId.Quit:
                ExitNow();
                break;
        }
    }

    /// <summary>
    /// Runs an action, and shows its failure in the menu. If the menu is closed, a notification shows
    /// the failure too.
    /// </summary>
    /// <returns>Whether it succeeded.</returns>
    private bool Perform(string failureTitle, Action action)
    {
        string? message = null;
        try
        {
            action();
        }
        catch (LidddddException e)
        {
            message = e.Message;
        }
        UpdateStatus();
        error = message;
        UpdateMenu();
        if (message is not null && !menu.IsOpen) tray.Notify(failureTitle, message);
        return message is null;
    }

    // The choice applies to the next session even if it cannot be saved for the next launch.
    private void Save(Preferences changed)
    {
        preferences = changed;
        preferencesStore.Save(changed);
    }

    /// <summary>
    /// Stops the session and leaves, even if the stop fails. The record is still there then, and the
    /// watchdog finishes the stop as soon as this process is gone.
    /// </summary>
    private void ExitNow()
    {
        if (isExiting) return;
        isExiting = true;
        try
        {
            engine.Shutdown(StopReason.AppExit);
        }
        catch (LidddddException)
        {
        }
        menu.Close();
        Native.PostQuitMessage(0);
    }

    private static uint Milliseconds(TimeSpan time) => (uint)time.TotalMilliseconds;
}
