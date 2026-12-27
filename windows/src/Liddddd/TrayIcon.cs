using System.Buffers.Binary;
using Liddddd.Core;
using Microsoft.Win32;

namespace Liddddd;

internal sealed unsafe class TrayIcon(nint window, uint callbackMessage)
{
    private const uint Id = 1;

    private readonly record struct Look(bool IsOn, bool IsLightTaskbar, int Size);

    private Look look;
    private string tooltip = "";
    private nint icon;
    private bool isAdded;

    /// <summary>Shows the state, in the taskbar's current theme and scale.</summary>
    /// <returns>False if there is no taskbar to show it in yet.</returns>
    public bool Update(bool isOn, string newTooltip)
    {
        var newLook = new Look(isOn, IsLightTaskbar(), IconSize());
        if (isAdded && newLook == look && newTooltip == tooltip) return true;

        var oldIcon = icon;
        if (icon == 0 || newLook != look) icon = LoadIcon(newLook);
        look = newLook;
        tooltip = newTooltip;

        var data = Data(Native.NIF_MESSAGE | Native.NIF_ICON | Native.NIF_TIP | Native.NIF_SHOWTIP);
        data.uCallbackMessage = callbackMessage;
        data.hIcon = icon;
        Copy(tooltip, data.szTip, 128);
        // Adding can report failure although the slow taskbar added the icon, so always try to change it first.
        var wasAdded = isAdded;
        isAdded = Native.Shell_NotifyIconW(Native.NIM_MODIFY, &data) != 0;
        if (!isAdded || !wasAdded)
        {
            isAdded = isAdded || Native.Shell_NotifyIconW(Native.NIM_ADD, &data) != 0;
            data.uVersion = Native.NOTIFYICON_VERSION_4;
            if (isAdded) _ = Native.Shell_NotifyIconW(Native.NIM_SETVERSION, &data);
        }
        if (oldIcon != icon && oldIcon != 0) _ = Native.DestroyIcon(oldIcon);
        return isAdded;
    }

    /// <summary>The next update adds the icon again. A new taskbar starts without it.</summary>
    public void Forget() => isAdded = false;

    public void Remove()
    {
        var data = Data(0);
        _ = Native.Shell_NotifyIconW(Native.NIM_DELETE, &data);
        isAdded = false;
    }

    public void Notify(string title, string message)
    {
        var data = Data(Native.NIF_INFO);
        data.dwInfoFlags = Native.NIIF_WARNING;
        Copy(title, data.szInfoTitle, 64);
        Copy(message, data.szInfo, 256);
        _ = Native.Shell_NotifyIconW(Native.NIM_MODIFY, &data);
    }

    /// <summary>Where the icon is on the screen, or null if it is not known.</summary>
    public ScreenArea? Area()
    {
        var identifier = new Native.NOTIFYICONIDENTIFIER
        {
            cbSize = (uint)sizeof(Native.NOTIFYICONIDENTIFIER), hWnd = window, uID = Id,
        };
        Native.RECT rect;
        if (Native.Shell_NotifyIconGetRect(&identifier, &rect) != 0) return null;
        return new(rect.Left, rect.Top, rect.Right, rect.Bottom);
    }

    private Native.NOTIFYICONDATAW Data(uint flags) => new()
    {
        cbSize = (uint)sizeof(Native.NOTIFYICONDATAW), hWnd = window, uID = Id, uFlags = flags,
    };

    private static void Copy(string text, char* target, int capacity)
    {
        var length = Math.Min(text.Length, capacity - 1);
        text.AsSpan(0, length).CopyTo(new Span<char>(target, length));
        target[length] = '\0';
    }

    private static bool IsLightTaskbar()
    {
        const string key = @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
        return Registry.GetValue(key, "SystemUsesLightTheme", 0) is 1;
    }

    private static int IconSize()
    {
        var taskbar = Native.FindWindowW("Shell_TrayWnd", null);
        var dpi = taskbar == 0 ? 0 : Native.GetDpiForWindow(taskbar);
        return Native.GetSystemMetricsForDpi(Native.SM_CXSMICON, dpi == 0 ? Native.GetDpiForSystem() : dpi);
    }

    private static nint LoadIcon(Look look)
    {
        var name = $"tray-{(look.IsOn ? "on" : "off")}-{(look.IsLightTaskbar ? "light" : "dark")}-taskbar.ico";
        using var stream = typeof(TrayIcon).Assembly.GetManifestResourceStream(name)!;
        var file = new byte[stream.Length];
        stream.ReadExactly(file);

        // The images are in order of size. Take the first that is large enough, or else the largest.
        var count = BinaryPrimitives.ReadUInt16LittleEndian(file.AsSpan(4));
        var entry = 0;
        while (entry < count - 1 && file[6 + 16 * entry] < look.Size) entry++;
        var directory = file.AsSpan(6 + 16 * entry, 16);
        var length = BinaryPrimitives.ReadUInt32LittleEndian(directory[8..]);
        var offset = BinaryPrimitives.ReadInt32LittleEndian(directory[12..]);
        const uint version = 0x00030000;
        fixed (byte* image = &file[offset])
            return Native.CreateIconFromResourceEx(image, length, 1, version, look.Size, look.Size, 0);
    }
}
