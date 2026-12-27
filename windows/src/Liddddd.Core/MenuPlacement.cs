namespace Liddddd.Core;

/// <summary>A rectangle on the screen in pixels. Right and Bottom are just outside it.</summary>
public readonly record struct ScreenArea(int Left, int Top, int Right, int Bottom)
{
    public int Width => Right - Left;
    public int Height => Bottom - Top;

    public bool Contains(int x, int y) => x >= Left && x < Right && y >= Top && y < Bottom;

    public ScreenArea Inset(int distance) =>
        new(Left + distance, Top + distance, Right - distance, Bottom - distance);

    /// <summary>Moves an area of this size as little as possible to fit into the work area.</summary>
    internal static ScreenArea Fit(int left, int top, int width, int height, ScreenArea workArea)
    {
        left = Math.Max(workArea.Left, Math.Min(left, workArea.Right - width));
        top = Math.Max(workArea.Top, Math.Min(top, workArea.Bottom - height));
        return new(left, top, left + width, top + height);
    }
}

/// <summary>
/// The corner that a menu keeps while its size changes. Tray menus open up and to the left, unless
/// the taskbar is at the top or the left.
/// </summary>
public sealed record MenuAnchor(int X, int Y, bool OpensLeft, bool OpensUp)
{
    public static MenuAnchor For(int x, int y, int width, int height, ScreenArea workArea) => new(
        x, y,
        OpensLeft: x - width >= workArea.Left || x - workArea.Left >= workArea.Right - x,
        OpensUp: y - height >= workArea.Top || y - workArea.Top >= workArea.Bottom - y);

    public ScreenArea Place(int width, int height, ScreenArea workArea) => ScreenArea.Fit(
        OpensLeft ? X - width : X, OpensUp ? Y - height : Y, width, height, workArea);
}

public static class SubmenuPlacement
{
    /// <summary>Puts a submenu to the right of its parent, or to the left if there is no room.</summary>
    /// <param name="top">Where the submenu's first row lines up with the row it belongs to.</param>
    /// <param name="overlap">How far the submenu covers its parent.</param>
    public static ScreenArea Place(
        ScreenArea parent, int top, int width, int height, int overlap, ScreenArea workArea)
    {
        var right = parent.Right - overlap;
        var left = parent.Left + overlap - width;
        var fitsRight = right + width <= workArea.Right;
        return ScreenArea.Fit(fitsRight || left < workArea.Left ? right : left, top, width, height, workArea);
    }
}
