using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

[assembly: DisableRuntimeMarshalling]
[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]

namespace Liddddd;

/// <summary>The Win32 functions and structures the app uses. BOOL results are ints.</summary>
internal static unsafe partial class Native
{
    // Windows and messages

    public const uint WM_ACTIVATE = 0x0006;
    public const uint WM_PAINT = 0x000F;
    public const uint WM_CLOSE = 0x0010;
    public const uint WM_QUERYENDSESSION = 0x0011;
    public const uint WM_ERASEBKGND = 0x0014;
    public const uint WM_ENDSESSION = 0x0016;
    public const uint WM_SETTINGCHANGE = 0x001A;
    public const uint WM_MOUSEACTIVATE = 0x0021;
    public const uint WM_CONTEXTMENU = 0x007B;
    public const uint WM_DISPLAYCHANGE = 0x007E;
    public const uint WM_KEYDOWN = 0x0100;
    public const uint WM_SYSKEYDOWN = 0x0104;
    public const uint WM_SYSCOMMAND = 0x0112;
    public const uint WM_TIMER = 0x0113;
    public const uint WM_MOUSEMOVE = 0x0200;
    public const uint WM_LBUTTONDOWN = 0x0201;
    public const uint WM_LBUTTONUP = 0x0202;
    public const uint WM_POWERBROADCAST = 0x0218;
    public const uint WM_MOUSELEAVE = 0x02A3;
    public const uint WM_DPICHANGED = 0x02E0;
    public const uint WM_APP = 0x8000;
    public const nint SC_MONITORPOWER = 0xF170;

    [StructLayout(LayoutKind.Sequential)]
    public struct WNDCLASSEXW
    {
        public uint cbSize;
        public uint style;
        public delegate* unmanaged<nint, uint, nint, nint, nint> lpfnWndProc;
        public int cbClsExtra;
        public int cbWndExtra;
        public nint hInstance;
        public nint hIcon;
        public nint hCursor;
        public nint hbrBackground;
        public char* lpszMenuName;
        public char* lpszClassName;
        public nint hIconSm;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct POINT
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct MSG
    {
        public nint hwnd;
        public uint message;
        public nint wParam;
        public nint lParam;
        public uint time;
        public POINT pt;
    }

    [LibraryImport("kernel32")]
    public static partial nint GetModuleHandleW(char* name);

    [LibraryImport("user32", SetLastError = true)]
    public static partial ushort RegisterClassExW(WNDCLASSEXW* windowClass);

    [LibraryImport("user32", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    public static partial nint CreateWindowExW(
        uint exStyle, string className, string windowName, uint style, int x, int y, int width, int height,
        nint parent, nint menu, nint instance, nint param);

    [LibraryImport("user32")]
    public static partial nint DefWindowProcW(nint window, uint message, nint wParam, nint lParam);

    [LibraryImport("user32")]
    public static partial int GetMessageW(MSG* message, nint window, uint min, uint max);

    [LibraryImport("user32")]
    public static partial nint DispatchMessageW(MSG* message);

    [LibraryImport("user32")]
    public static partial int PostMessageW(nint window, uint message, nint wParam, nint lParam);

    [LibraryImport("user32")]
    public static partial void PostQuitMessage(int exitCode);

    [LibraryImport("user32", StringMarshalling = StringMarshalling.Utf16)]
    public static partial uint RegisterWindowMessageW(string name);

    [LibraryImport("user32", StringMarshalling = StringMarshalling.Utf16)]
    public static partial nint FindWindowW(string className, string? windowName);

    [LibraryImport("user32")]
    public static partial uint GetWindowThreadProcessId(nint window, uint* processId);

    [LibraryImport("user32")]
    public static partial int SetForegroundWindow(nint window);

    [LibraryImport("user32")]
    public static partial nint GetForegroundWindow();

    [LibraryImport("user32")]
    public static partial int AllowSetForegroundWindow(uint processId);

    [LibraryImport("user32")]
    public static partial int InvalidateRect(nint window, RECT* rect, int erase);

    [LibraryImport("user32")]
    public static partial nuint SetTimer(nint window, nuint id, uint milliseconds, nint callback);

    [LibraryImport("user32")]
    public static partial int KillTimer(nint window, nuint id);

    [LibraryImport("user32")]
    public static partial int GetCursorPos(POINT* point);

    [LibraryImport("user32")]
    public static partial uint GetDpiForWindow(nint window);

    [LibraryImport("user32")]
    public static partial uint GetDpiForSystem();

    public const int SM_CXSCREEN = 0;
    public const int SM_CYSCREEN = 1;
    public const int SM_CXSMICON = 49;

    [LibraryImport("user32")]
    public static partial int GetSystemMetrics(int index);

    [LibraryImport("user32")]
    public static partial int GetSystemMetricsForDpi(int index, uint dpi);

    // The menu's windows

    public const uint CS_DBLCLKS = 0x8;
    public const uint CS_DROPSHADOW = 0x20000;
    public const uint WS_POPUP = 0x80000000;
    public const uint WS_EX_TOPMOST = 0x8;
    public const uint WS_EX_TOOLWINDOW = 0x80;
    public const uint WS_EX_NOACTIVATE = 0x08000000;
    public const int SW_SHOWNOACTIVATE = 4;
    public const uint SWP_NOZORDER = 0x4;
    public const uint SWP_NOACTIVATE = 0x10;
    public const uint SWP_NOCOPYBITS = 0x100;
    public const nint MA_NOACTIVATE = 3;
    public const nint IDC_ARROW = 32512;
    public const uint DWMWA_CLOAK = 13;
    public const uint DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
    public const uint DWMWA_WINDOW_CORNER_PREFERENCE = 33;
    public const uint DWMWA_BORDER_COLOR = 34;
    public const int DWMWCP_ROUND = 2;
    public const uint MONITOR_DEFAULTTONEAREST = 2;
    public const int MDT_EFFECTIVE_DPI = 0;

    [StructLayout(LayoutKind.Sequential)]
    public struct PAINTSTRUCT
    {
        public nint hdc;
        public int fErase;
        public RECT rcPaint;
        public int fRestore;
        public int fIncUpdate;
        public fixed byte rgbReserved[32];
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct MONITORINFO
    {
        public uint cbSize;
        public RECT rcMonitor;
        public RECT rcWork;
        public uint dwFlags;
    }

    [LibraryImport("user32")]
    public static partial int DestroyWindow(nint window);

    [LibraryImport("user32")]
    public static partial int ShowWindow(nint window, int command);

    [LibraryImport("user32")]
    public static partial int UpdateWindow(nint window);

    [LibraryImport("user32")]
    public static partial int SetWindowPos(
        nint window, nint after, int x, int y, int width, int height, uint flags);

    [LibraryImport("user32", StringMarshalling = StringMarshalling.Utf16)]
    public static partial int SetWindowTextW(nint window, string text);

    [LibraryImport("user32")]
    public static partial nint BeginPaint(nint window, PAINTSTRUCT* paint);

    [LibraryImport("user32")]
    public static partial int EndPaint(nint window, PAINTSTRUCT* paint);

    [LibraryImport("user32")]
    public static partial nint LoadCursorW(nint instance, nint name);

    [LibraryImport("dwmapi")]
    public static partial int DwmSetWindowAttribute(nint window, uint attribute, void* value, uint size);

    [LibraryImport("user32")]
    public static partial nint MonitorFromPoint(POINT point, uint flags);

    [LibraryImport("user32")]
    public static partial int GetMonitorInfoW(nint monitor, MONITORINFO* info);

    [LibraryImport("shcore")]
    public static partial int GetDpiForMonitor(nint monitor, int type, uint* dpiX, uint* dpiY);

    // Mouse and keyboard

    public const uint TME_LEAVE = 2;
    public const int VK_LBUTTON = 0x01;
    public const int VK_RBUTTON = 0x02;
    public const int VK_RETURN = 0x0D;
    public const int VK_ESCAPE = 0x1B;
    public const int VK_SPACE = 0x20;
    public const int VK_END = 0x23;
    public const int VK_HOME = 0x24;
    public const int VK_LEFT = 0x25;
    public const int VK_UP = 0x26;
    public const int VK_RIGHT = 0x27;
    public const int VK_DOWN = 0x28;

    [StructLayout(LayoutKind.Sequential)]
    public struct TRACKMOUSEEVENT
    {
        public uint cbSize;
        public uint dwFlags;
        public nint hwndTrack;
        public uint dwHoverTime;
    }

    [LibraryImport("user32")]
    public static partial int TrackMouseEvent(TRACKMOUSEEVENT* track);

    [LibraryImport("user32")]
    public static partial short GetAsyncKeyState(int key);

    // Appearance and accessibility

    public const uint SPI_GETHIGHCONTRAST = 0x42;
    public const uint SPI_GETMENUSHOWDELAY = 0x6A;
    public const uint HCF_HIGHCONTRASTON = 1;
    public const int COLOR_MENU = 4;
    public const int COLOR_MENUTEXT = 7;
    public const int COLOR_HIGHLIGHT = 13;
    public const int COLOR_HIGHLIGHTTEXT = 14;
    public const uint EVENT_OBJECT_FOCUS = 0x8005;
    public const int OBJID_CLIENT = -4;

    [StructLayout(LayoutKind.Sequential)]
    public struct HIGHCONTRASTW
    {
        public uint cbSize;
        public uint dwFlags;
        public char* lpszDefaultScheme;
    }

    [LibraryImport("user32")]
    public static partial int SystemParametersInfoW(uint action, uint parameter, void* value, uint flags);

    [LibraryImport("user32")]
    public static partial uint GetSysColor(int index);

    [LibraryImport("user32")]
    public static partial void NotifyWinEvent(uint winEvent, nint window, int objectId, int childId);

    [LibraryImport("ole32")]
    public static partial int CoCreateInstance(Guid* type, nint outer, int context, Guid* id, void** instance);

    // Tray icon

    public const uint NIM_ADD = 0;
    public const uint NIM_MODIFY = 1;
    public const uint NIM_DELETE = 2;
    public const uint NIM_SETVERSION = 4;
    public const uint NIF_MESSAGE = 0x01;
    public const uint NIF_ICON = 0x02;
    public const uint NIF_TIP = 0x04;
    public const uint NIF_INFO = 0x10;
    public const uint NIF_SHOWTIP = 0x80;
    public const uint NIIF_WARNING = 2;
    public const uint NOTIFYICON_VERSION_4 = 4;
    public const uint NIN_SELECT = 0x400;
    public const uint NIN_KEYSELECT = 0x401;

    [StructLayout(LayoutKind.Sequential)]
    public struct NOTIFYICONDATAW
    {
        public uint cbSize;
        public nint hWnd;
        public uint uID;
        public uint uFlags;
        public uint uCallbackMessage;
        public nint hIcon;
        public fixed char szTip[128];
        public uint dwState;
        public uint dwStateMask;
        public fixed char szInfo[256];
        public uint uVersion;
        public fixed char szInfoTitle[64];
        public uint dwInfoFlags;
        public Guid guidItem;
        public nint hBalloonIcon;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct NOTIFYICONIDENTIFIER
    {
        public uint cbSize;
        public nint hWnd;
        public uint uID;
        public Guid guidItem;
    }

    [LibraryImport("shell32")]
    public static partial int Shell_NotifyIconW(uint message, NOTIFYICONDATAW* data);

    [LibraryImport("shell32")]
    public static partial int Shell_NotifyIconGetRect(NOTIFYICONIDENTIFIER* identifier, RECT* rect);

    [LibraryImport("user32")]
    public static partial nint CreateIconFromResourceEx(
        byte* bits, uint size, int isIcon, uint version, int width, int height, uint flags);

    [LibraryImport("user32")]
    public static partial int DestroyIcon(nint icon);

    [LibraryImport("shell32", StringMarshalling = StringMarshalling.Utf16)]
    public static partial nint ShellExecuteW(
        nint window, string? verb, string file, string? parameters, string? directory, int show);

    // Processes

    public const uint SYNCHRONIZE = 0x00100000;
    public const uint STARTF_FORCEOFFFEEDBACK = 0x80;

    [StructLayout(LayoutKind.Sequential)]
    public struct STARTUPINFOW
    {
        public uint cb;
        public char* lpReserved;
        public char* lpDesktop;
        public char* lpTitle;
        public uint dwX, dwY, dwXSize, dwYSize, dwXCountChars, dwYCountChars, dwFillAttribute;
        public uint dwFlags;
        public ushort wShowWindow;
        public ushort cbReserved2;
        public byte* lpReserved2;
        public nint hStdInput, hStdOutput, hStdError;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct PROCESS_INFORMATION
    {
        public nint hProcess;
        public nint hThread;
        public uint dwProcessId;
        public uint dwThreadId;
    }

    [LibraryImport("kernel32", SetLastError = true)]
    public static partial int CreateProcessW(
        char* application, char* commandLine, nint processAttributes, nint threadAttributes, int inheritHandles,
        uint flags, nint environment, char* directory, STARTUPINFOW* startupInfo, PROCESS_INFORMATION* information);

    [LibraryImport("kernel32", SetLastError = true)]
    public static partial nint OpenProcess(uint access, int inheritHandle, uint processId);

    [LibraryImport("kernel32")]
    public static partial int TerminateProcess(nint process, uint exitCode);

    [LibraryImport("kernel32")]
    public static partial int CloseHandle(nint handle);

    [LibraryImport("kernel32")]
    public static partial nint GetCurrentProcess();

    [StructLayout(LayoutKind.Sequential)]
    public struct TOKEN_PRIVILEGES
    {
        public uint PrivilegeCount;
        public uint LuidLow;
        public int LuidHigh;
        public uint Attributes;
    }

    public const uint TOKEN_ADJUST_PRIVILEGES = 0x20;
    public const uint SE_PRIVILEGE_ENABLED = 2;

    [LibraryImport("advapi32")]
    public static partial int OpenProcessToken(nint process, uint access, nint* token);

    [LibraryImport("advapi32", StringMarshalling = StringMarshalling.Utf16)]
    public static partial int LookupPrivilegeValueW(string? system, string name, uint* luid);

    [LibraryImport("advapi32")]
    public static partial int AdjustTokenPrivileges(
        nint token, int disableAll, TOKEN_PRIVILEGES* state, uint length, nint previous, nint returnLength);

    // Power

    public const nint PBT_APMRESUMEAUTOMATIC = 0x12;
    public const nint PBT_POWERSETTINGCHANGE = 0x8013;
    public const int SystemPowerCapabilities = 4;
    public const uint ACCESS_SCHEME = 16;
    public const uint ERROR_NO_MORE_ITEMS = 259;
    public const int PowerRequestDisplayRequired = 0;
    public const int PowerRequestSystemRequired = 1;
    public const uint EWX_POWEROFF = 0x8;
    public const uint EWX_FORCEIFHUNG = 0x10;
    public const uint EWX_HYBRID_SHUTDOWN = 0x400000;
    public const uint SHTDN_REASON_FLAG_PLANNED = 0x80000000;

    [StructLayout(LayoutKind.Sequential)]
    public struct SYSTEM_POWER_STATUS
    {
        public byte ACLineStatus;
        public byte BatteryFlag;
        public byte BatteryLifePercent;
        public byte SystemStatusFlag;
        public uint BatteryLifeTime;
        public uint BatteryFullLifeTime;
    }

    /// <summary>The start of SYSTEM_POWER_CAPABILITIES. The rest is only there for its size.</summary>
    [StructLayout(LayoutKind.Explicit, Size = 76)]
    public struct SYSTEM_POWER_CAPABILITIES
    {
        [FieldOffset(2)] public byte LidPresent;
        [FieldOffset(5)] public byte SystemS3;
        [FieldOffset(20)] public byte AoAc;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct POWERBROADCAST_SETTING
    {
        public Guid PowerSetting;
        public uint DataLength;
        public uint Data;
    }

    /// <summary>With a simple reason string. The union's other member is larger.</summary>
    [StructLayout(LayoutKind.Sequential, Size = 32)]
    public struct REASON_CONTEXT
    {
        public uint Version;
        public uint Flags;
        public char* SimpleReasonString;
    }

    [LibraryImport("powrprof")]
    public static partial int CallNtPowerInformation(
        int level, nint input, uint inputLength, SYSTEM_POWER_CAPABILITIES* output, uint outputLength);

    [LibraryImport("kernel32")]
    public static partial int GetSystemPowerStatus(SYSTEM_POWER_STATUS* status);

    [LibraryImport("user32", SetLastError = true)]
    public static partial nint RegisterPowerSettingNotification(nint recipient, Guid* setting, uint flags);

    [LibraryImport("powrprof")]
    public static partial uint PowerGetActiveScheme(nint root, Guid** scheme);

    [LibraryImport("powrprof")]
    public static partial uint PowerSetActiveScheme(nint root, Guid* scheme);

    [LibraryImport("powrprof")]
    public static partial uint PowerEnumerate(
        nint root, Guid* scheme, Guid* subgroup, uint access, uint index, Guid* buffer, uint* size);

    [LibraryImport("powrprof")]
    public static partial uint PowerReadACValueIndex(
        nint root, Guid* scheme, Guid* subgroup, Guid* setting, uint* value);

    [LibraryImport("powrprof")]
    public static partial uint PowerReadDCValueIndex(
        nint root, Guid* scheme, Guid* subgroup, Guid* setting, uint* value);

    [LibraryImport("powrprof")]
    public static partial uint PowerWriteACValueIndex(
        nint root, Guid* scheme, Guid* subgroup, Guid* setting, uint value);

    [LibraryImport("powrprof")]
    public static partial uint PowerWriteDCValueIndex(
        nint root, Guid* scheme, Guid* subgroup, Guid* setting, uint value);

    [LibraryImport("kernel32")]
    public static partial nint LocalFree(void* memory);

    [LibraryImport("kernel32", SetLastError = true)]
    public static partial nint PowerCreateRequest(REASON_CONTEXT* context);

    [LibraryImport("kernel32", SetLastError = true)]
    public static partial int PowerSetRequest(nint request, int type);

    [LibraryImport("powrprof")]
    public static partial byte SetSuspendState(byte hibernate, byte force, byte disableWakeEvents);

    [LibraryImport("user32")]
    public static partial int ExitWindowsEx(uint flags, uint reason);

    // Performance counters

    public const uint PDH_FMT_DOUBLE = 0x200;
    public const uint PDH_FMT_NOSCALE = 0x1000;
    public const uint PDH_FMT_NOCAP100 = 0x8000;

    [StructLayout(LayoutKind.Explicit, Size = 24)]
    public struct PDH_FMT_COUNTERVALUE_ITEM_W
    {
        [FieldOffset(8)] public uint CStatus;
        [FieldOffset(16)] public double DoubleValue;
    }

    [LibraryImport("pdh", StringMarshalling = StringMarshalling.Utf16)]
    public static partial uint PdhOpenQueryW(string? dataSource, nuint userData, nint* query);

    [LibraryImport("pdh", StringMarshalling = StringMarshalling.Utf16)]
    public static partial uint PdhAddEnglishCounterW(nint query, string path, nuint userData, nint* counter);

    [LibraryImport("pdh")]
    public static partial uint PdhCollectQueryData(nint query);

    [LibraryImport("pdh")]
    public static partial uint PdhGetFormattedCounterArrayW(
        nint counter, uint format, uint* bufferSize, uint* itemCount, PDH_FMT_COUNTERVALUE_ITEM_W* items);

    [LibraryImport("pdh")]
    public static partial uint PdhCloseQuery(nint query);
}
