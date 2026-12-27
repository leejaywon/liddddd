using System.ComponentModel;
using System.Runtime.InteropServices;
using Liddddd.Core;

namespace Liddddd;

/// <summary>
/// The tray menu and its submenus: borderless windows that show <see cref="MenuModel"/>'s rows like a
/// Windows 11 context menu. Windows cannot style its own popup menus this way, and closes them after
/// every choice.
/// </summary>
/// <param name="owner">A window of this thread.</param>
/// <param name="choose">Called for a chosen row. The menu stays open unless this closes it.</param>
/// <param name="deactivated">Called when another window becomes active, which also closes the menu.</param>
/// <param name="closed">Called after the menu closed for any reason.</param>
internal sealed unsafe class PopupMenu(nint owner, Action<MenuItem> choose, Action deactivated, Action closed)
{
    /// <summary>One window: the menu itself, or a submenu of the one before it.</summary>
    private sealed class Level(nint window, IReadOnlyList<MenuItem> items, int? parentRow)
    {
        public nint Window { get; } = window;
        public IReadOnlyList<MenuItem> Items { get; set; } = items;
        /// <summary>The row of the menu before it that this submenu belongs to.</summary>
        public int? ParentRow { get; set; } = parentRow;
        public required MenuLayout Layout { get; set; }
        public ScreenArea Area { get; set; }
        public int? Selected { get; set; }
        public int? Pressed { get; set; }
    }

    private const string WindowClass = "Liddddd.Menu";
    private const uint CloseMessage = Native.WM_APP + 1;
    private const nuint SubmenuTimer = 1;
    private const nuint OutsideClickTimer = 2;
    private const uint OutsideClickInterval = 50;
    // At 100%, between the menu and the taskbar or the screen's edge.
    private const int ScreenMargin = 8;

    private static PopupMenu? current;
    private static bool isClassRegistered;

    private readonly List<Level> levels = [];
    private MenuFonts? fonts;
    private MenuTheme theme = MenuTheme.Current();
    private MenuAnchor? anchor;
    private ScreenArea workArea;

    // The level that the keyboard acts on, which is where the selection changed last.
    private int focus;
    private bool isMouseSelecting;
    private Native.POINT lastCursor;
    // The level whose submenu the timer opens or closes.
    private int waitingLevel;
    private string announced = "";

    public bool IsOpen => levels.Count > 0;

    /// <param name="x">Where the menu's corner should be, usually at the cursor.</param>
    public void Open(IReadOnlyList<MenuItem> items, int x, int y)
    {
        Close();
        current = this;
        theme = MenuTheme.Current();
        var (monitorArea, scale) = Monitor(x, y);
        workArea = monitorArea.Inset((int)(ScreenMargin * scale));
        fonts = new MenuFonts(scale, MenuTheme.TextScale());
        focus = 0;
        isMouseSelecting = false;
        lastCursor = CursorPosition();

        var layout = new MenuLayout(items, fonts);
        anchor = MenuAnchor.For(x, y, layout.Width, layout.Height, workArea);
        var root = Show(items, layout, anchor.Place(layout.Width, layout.Height, workArea), parentRow: null);
        announced = "";
        Announce(MenuBehavior.SpokenSummary(items), isMenuItem: false);
        // The menu needs the foreground for the keyboard, and to notice clicks elsewhere.
        _ = Native.SetForegroundWindow(root.Window);
        if (Native.GetForegroundWindow() != root.Window)
            _ = Native.SetTimer(root.Window, OutsideClickTimer, OutsideClickInterval, 0);
    }

    /// <summary>Shows changed rows in the open menu. The corner it opened from stays where it is.</summary>
    public void Update(IReadOnlyList<MenuItem> items)
    {
        if (!IsOpen) return;
        var oldItems = levels[0].Items;
        Update(levels[0], items, layout => anchor!.Place(layout.Width, layout.Height, workArea));
        if (levels.Count > 1)
        {
            var submenu = levels[1];
            var id = oldItems[submenu.ParentRow!.Value].Id;
            if (items.Index().FirstOrDefault(row => row.Item.Id == id) is { Item: { } parent, Index: var row })
            {
                submenu.ParentRow = row;
                Update(submenu, parent.Children, layout => PlaceSubmenu(levels[0], row, layout));
            }
            else
            {
                CloseSubmenus(0);
            }
        }
        if (isMouseSelecting) SelectAtCursor();

        if (levels[focus].Selected is null)
        {
            if (!MenuBehavior.HaveSameRows(items, oldItems))
                Announce(MenuBehavior.SpokenSummary(items), isMenuItem: false);
            return;
        }
        // Nobody can select the error, but it is why the menu changed.
        AnnounceSelection(prefix: ErrorText(items) is { } error && error != ErrorText(oldItems) ? $"{error} " : "");
    }

    private static string? ErrorText(IReadOnlyList<MenuItem> items) =>
        items.FirstOrDefault(item => item.Id == MenuItemId.Error)?.Text;

    private void Update(Level level, IReadOnlyList<MenuItem> items, Func<MenuLayout, ScreenArea> place)
    {
        // Digits have different widths, and the menu should not move with every new minute.
        var hasSameRows = MenuBehavior.HaveSameRows(items, level.Items);
        var minimumWidth = hasSameRows ? level.Layout.Width : 0;
        if (level.Selected is { } selected) level.Selected = MenuBehavior.Follow(level.Items[selected], items);
        if (!hasSameRows) level.Pressed = null;
        level.Items = items;
        level.Layout = new MenuLayout(items, fonts!, minimumWidth);

        var area = place(level.Layout);
        if (area != level.Area)
        {
            level.Area = area;
            _ = Native.SetWindowPos(
                level.Window, 0, area.Left, area.Top, area.Width, area.Height,
                Native.SWP_NOZORDER | Native.SWP_NOACTIVATE | Native.SWP_NOCOPYBITS);
        }
        Repaint(level);
        _ = Native.UpdateWindow(level.Window);
    }

    /// <summary>Follows a change of the system's theme.</summary>
    public void UpdateTheme()
    {
        theme = MenuTheme.Current();
        foreach (var level in levels)
        {
            SetFrame(level.Window);
            Repaint(level);
        }
    }

    public void Close()
    {
        if (!IsOpen) return;
        CloseLevels(0);
        fonts!.Dispose();
        fonts = null;
        closed();
    }

    // Windows

    private Level Show(IReadOnlyList<MenuItem> items, MenuLayout layout, ScreenArea area, int? parentRow)
    {
        RegisterWindowClass();
        var isRoot = levels.Count == 0;
        var window = Native.CreateWindowExW(
            Native.WS_EX_TOPMOST | Native.WS_EX_TOOLWINDOW | (isRoot ? 0 : Native.WS_EX_NOACTIVATE),
            WindowClass, LidddddConstants.ProductName, Native.WS_POPUP,
            area.Left, area.Top, area.Width, area.Height,
            isRoot ? owner : levels[0].Window, 0, Native.GetModuleHandleW(null), 0);
        if (window == 0) throw new Win32Exception();
        var level = new Level(window, items, parentRow) { Layout = layout, Area = area };
        levels.Add(level);
        SetFrame(window);

        // Hidden until it is painted, because it would be black for a moment.
        SetAttribute(window, Native.DWMWA_CLOAK, 1);
        _ = Native.ShowWindow(window, Native.SW_SHOWNOACTIVATE);
        _ = Native.UpdateWindow(window);
        SetAttribute(window, Native.DWMWA_CLOAK, 0);
        return level;
    }

    /// <summary>Lets Windows add rounded corners, a border and a shadow.</summary>
    private void SetFrame(nint window)
    {
        static int Channel(float value) => (int)MathF.Round(value * 255);
        SetAttribute(window, Native.DWMWA_USE_IMMERSIVE_DARK_MODE, theme.IsDark ? 1 : 0);
        SetAttribute(window, Native.DWMWA_WINDOW_CORNER_PREFERENCE, Native.DWMWCP_ROUND);
        SetAttribute(
            window, Native.DWMWA_BORDER_COLOR,
            Channel(theme.Border.R) | Channel(theme.Border.G) << 8 | Channel(theme.Border.B) << 16);
    }

    private static void SetAttribute(nint window, uint attribute, int value) =>
        _ = Native.DwmSetWindowAttribute(window, attribute, &value, sizeof(int));

    private void CloseLevels(int first)
    {
        while (levels.Count > first)
        {
            var window = levels[^1].Window;
            // First, so that the messages of a closing window find nothing to act on.
            levels.RemoveAt(levels.Count - 1);
            _ = Native.DestroyWindow(window);
        }
        focus = Math.Min(focus, Math.Max(0, levels.Count - 1));
    }

    private static void Repaint(Level level) => _ = Native.InvalidateRect(level.Window, null, 0);

    private static (ScreenArea WorkArea, float Scale) Monitor(int x, int y)
    {
        var monitor = Native.MonitorFromPoint(new Native.POINT { X = x, Y = y }, Native.MONITOR_DEFAULTTONEAREST);
        var info = new Native.MONITORINFO { cbSize = (uint)sizeof(Native.MONITORINFO) };
        _ = Native.GetMonitorInfoW(monitor, &info);
        uint dpiX, dpiY;
        var hasDpi = Native.GetDpiForMonitor(monitor, Native.MDT_EFFECTIVE_DPI, &dpiX, &dpiY) == 0;
        var work = info.rcWork;
        return (new(work.Left, work.Top, work.Right, work.Bottom), (hasDpi ? dpiX : 96) / 96f);
    }

    private static void RegisterWindowClass()
    {
        if (isClassRegistered) return;
        fixed (char* className = WindowClass)
        {
            var windowClass = new Native.WNDCLASSEXW
            {
                cbSize = (uint)sizeof(Native.WNDCLASSEXW),
                // With double clicks, the second one is no normal click. Start turns into Stop below the
                // mouse, and a double click must not choose both.
                style = Native.CS_DROPSHADOW | Native.CS_DBLCLKS,
                lpfnWndProc = &WindowProcedure,
                hInstance = Native.GetModuleHandleW(null),
                hCursor = Native.LoadCursorW(0, Native.IDC_ARROW),
                lpszClassName = className,
            };
            if (Native.RegisterClassExW(&windowClass) == 0) throw new Win32Exception();
        }
        isClassRegistered = true;
    }

    // Messages

    [UnmanagedCallersOnly]
    private static nint WindowProcedure(nint window, uint message, nint wParam, nint lParam)
    {
        var index = current?.levels.FindIndex(level => level.Window == window) ?? -1;
        return index >= 0 && current!.Handle(index, message, wParam, lParam) is { } result
            ? result : Native.DefWindowProcW(window, message, wParam, lParam);
    }

    /// <returns>Null for the default handling.</returns>
    private nint? Handle(int index, uint message, nint wParam, nint lParam)
    {
        var level = levels[index];
        switch (message)
        {
            case Native.WM_PAINT:
                Paint(level);
                return 0;

            case Native.WM_ERASEBKGND:
                return 1;

            case Native.WM_MOUSEACTIVATE when index > 0:
                return Native.MA_NOACTIVATE;

            case Native.WM_ACTIVATE when index == 0:
                if ((wParam & 0xFFFF) != 0)
                {
                    _ = Native.KillTimer(level.Window, OutsideClickTimer);
                    return null;
                }
                deactivated();
                // Not now, because Windows is still busy changing the active window.
                _ = Native.PostMessageW(level.Window, CloseMessage, 0, 0);
                return 0;

            case CloseMessage:
            case Native.WM_CLOSE:
            case Native.WM_DISPLAYCHANGE:
                Close();
                return 0;

            case Native.WM_DPICHANGED:
                // The menu already has the size for the monitor it opened on.
                return 0;

            case Native.WM_TIMER:
                if ((nuint)wParam == SubmenuTimer) ShowWaitingSubmenu();
                else CloseAfterOutsideClick();
                return 0;

            case Native.WM_MOUSEMOVE:
                MoveMouse(index, RowAt(level, lParam));
                return 0;

            case Native.WM_MOUSELEAVE:
                if (isMouseSelecting) Select(index, null);
                level.Pressed = null;
                return 0;

            case Native.WM_LBUTTONDOWN:
                level.Pressed = RowAt(level, lParam);
                return 0;

            case Native.WM_LBUTTONUP:
                var pressed = level.Pressed;
                level.Pressed = null;
                if (pressed is { } row && RowAt(level, lParam) == row) Choose(index, row, isKeyboard: false);
                return 0;

            case Native.WM_KEYDOWN:
                PressKey((int)wParam);
                return 0;

            case Native.WM_SYSKEYDOWN:
                // Alt and F10 also leave Windows' own menus.
                Close();
                return 0;

            default:
                return null;
        }
    }

    private void Paint(Level level)
    {
        Native.PAINTSTRUCT paint;
        var deviceContext = Native.BeginPaint(level.Window, &paint);
        // The row of an open submenu stays highlighted while the mouse is in the submenu.
        level.Layout.Draw(deviceContext, theme, level.Selected ?? ChildOf(level)?.ParentRow);
        _ = Native.EndPaint(level.Window, &paint);
    }

    private Level? ChildOf(Level level) => levels.ElementAtOrDefault(levels.IndexOf(level) + 1);

    // Selecting and choosing

    private void Select(int index, int? row)
    {
        var level = levels[index];
        if (level.Selected == row) return;
        level.Selected = row;
        Repaint(level);
    }

    private void AnnounceSelection(string prefix = "")
    {
        var level = levels[focus];
        if (level.Selected is { } row) Announce(prefix + MenuBehavior.SpokenText(level.Items[row]), isMenuItem: true);
    }

    private void Announce(string text, bool isMenuItem)
    {
        // The menu is also refreshed when nothing changed.
        if (text == announced) return;
        announced = text;
        // Only the first window has the keyboard, so it speaks for the submenus too.
        ScreenReader.Announce(levels[0].Window, text, isMenuItem);
    }

    private static int? RowAt(Level level, nint position)
    {
        int x = (short)(position & 0xFFFF), y = (short)(position >> 16 & 0xFFFF);
        return x >= 0 && x < level.Area.Width ? level.Layout.RowAt(y) : null;
    }

    private void MoveMouse(int index, int? row)
    {
        var cursor = CursorPosition();
        // Windows also reports a mouse that rests while the menu appears or changes below it.
        if (cursor.X == lastCursor.X && cursor.Y == lastCursor.Y) return;
        lastCursor = cursor;
        isMouseSelecting = true;

        var track = new Native.TRACKMOUSEEVENT
        {
            cbSize = (uint)sizeof(Native.TRACKMOUSEEVENT), dwFlags = Native.TME_LEAVE, hwndTrack = levels[index].Window,
        };
        _ = Native.TrackMouseEvent(&track);

        for (var parent = 0; parent < index; parent++)
        {
            // The mouse may have crossed other rows on its way into the submenu.
            Select(parent, levels[parent + 1].ParentRow);
            if (waitingLevel == parent) _ = Native.KillTimer(levels[0].Window, SubmenuTimer);
        }
        if (focus == index && levels[index].Selected == row) return;
        focus = index;
        Select(index, row);
        AnnounceSelection();

        var openRow = ChildOf(levels[index])?.ParentRow;
        var isSubmenu = row is { } selected && levels[index].Items[selected].Kind == MenuItemKind.Submenu;
        if (row == openRow || (openRow is null && !isSubmenu))
        {
            _ = Native.KillTimer(levels[0].Window, SubmenuTimer);
            return;
        }
        waitingLevel = index;
        uint delay = 400;
        _ = Native.SystemParametersInfoW(Native.SPI_GETMENUSHOWDELAY, 0, &delay, 0);
        _ = Native.SetTimer(levels[0].Window, SubmenuTimer, delay, 0);
    }

    private void SelectAtCursor()
    {
        var cursor = CursorPosition();
        var found = levels.FindLastIndex(level => level.Area.Contains(cursor.X, cursor.Y));
        for (var i = 0; i < levels.Count; i++)
        {
            Select(i, i == found ? levels[i].Layout.RowAt(cursor.Y - levels[i].Area.Top) : null);
        }
    }

    private void ShowWaitingSubmenu()
    {
        _ = Native.KillTimer(levels[0].Window, SubmenuTimer);
        if (waitingLevel >= levels.Count) return;
        var level = levels[waitingLevel];
        if (level.Selected is { } row && level.Items[row].Kind == MenuItemKind.Submenu)
            OpenSubmenu(waitingLevel, row);
        else
            CloseSubmenus(waitingLevel);
    }

    private void OpenSubmenu(int index, int row)
    {
        var parent = levels[index];
        if (ChildOf(parent)?.ParentRow == row) return;
        CloseSubmenus(index);
        var items = parent.Items[row].Children;
        var layout = new MenuLayout(items, fonts!);
        _ = Show(items, layout, PlaceSubmenu(parent, row, layout), row);
    }

    private void CloseSubmenus(int index)
    {
        if (levels.Count == index + 1) return;
        CloseLevels(index + 1);
        Repaint(levels[index]);
    }

    private ScreenArea PlaceSubmenu(Level parent, int row, MenuLayout layout) => SubmenuPlacement.Place(
        parent.Area, parent.Area.Top + parent.Layout.RowTop(row) - layout.FirstRow,
        layout.Width, layout.Height, layout.SubmenuOverlap, workArea);

    private void Choose(int index, int row, bool isKeyboard)
    {
        var item = levels[index].Items[row];
        if (item.Kind != MenuItemKind.Submenu)
        {
            choose(item);
            return;
        }
        _ = Native.KillTimer(levels[0].Window, SubmenuTimer);
        OpenSubmenu(index, row);
        if (isKeyboard) SelectWithKeyboard(index + 1, MenuBehavior.Next(levels[index + 1].Items, null, 1));
    }

    private void SelectWithKeyboard(int index, int? row)
    {
        isMouseSelecting = false;
        _ = Native.KillTimer(levels[0].Window, SubmenuTimer);
        CloseSubmenus(index);
        focus = index;
        Select(index, row);
        AnnounceSelection();
    }

    private void PressKey(int key)
    {
        var level = levels[focus];
        var row = level.Selected ?? ChildOf(level)?.ParentRow;
        switch (key)
        {
            case Native.VK_DOWN:
                SelectWithKeyboard(focus, MenuBehavior.Next(level.Items, row, 1));
                break;
            case Native.VK_UP:
                SelectWithKeyboard(focus, MenuBehavior.Next(level.Items, row, -1));
                break;
            case Native.VK_HOME:
                SelectWithKeyboard(focus, MenuBehavior.Next(level.Items, null, 1));
                break;
            case Native.VK_END:
                SelectWithKeyboard(focus, MenuBehavior.Next(level.Items, null, -1));
                break;
            case Native.VK_RIGHT when row is { } submenu && level.Items[submenu].Kind == MenuItemKind.Submenu:
                Choose(focus, submenu, isKeyboard: true);
                break;
            case Native.VK_RETURN or Native.VK_SPACE when row is { } chosen:
                Choose(focus, chosen, isKeyboard: true);
                break;
            case Native.VK_LEFT or Native.VK_ESCAPE when levels.Count > 1:
                SelectWithKeyboard(levels.Count - 2, levels[^1].ParentRow);
                break;
            case Native.VK_ESCAPE:
                Close();
                break;
        }
    }

    // Only needed if Windows did not make the menu the active window, so that it cannot lose that.
    private void CloseAfterOutsideClick()
    {
        var cursor = CursorPosition();
        var isMouseDown =
            Native.GetAsyncKeyState(Native.VK_LBUTTON) < 0 || Native.GetAsyncKeyState(Native.VK_RBUTTON) < 0;
        if (isMouseDown && !levels.Any(level => level.Area.Contains(cursor.X, cursor.Y))) Close();
    }

    public static Native.POINT CursorPosition()
    {
        Native.POINT point;
        return Native.GetCursorPos(&point) != 0 ? point : default;
    }
}
