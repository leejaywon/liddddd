using Liddddd.Core;
using Rect = Liddddd.Direct2D.Rect;

namespace Liddddd;

/// <summary>
/// The sizes of one menu's rows, and how to draw them. The lengths are measured from Explorer's
/// context menu on Windows 11 at 100%.
/// </summary>
internal sealed unsafe class MenuLayout
{
    // From the window's edge to the list, including the border.
    private const int BorderWidth = 1;
    private const int ListPadding = 3;
    private const int RowHeight = 32;
    private const int SeparatorHeight = 9;
    private const int LineHeight = 19;
    private const int HighlightInsetX = 5;
    private const int HighlightInsetY = 2;
    private const int HighlightRadius = 4;
    private const int IconLeft = 16;
    private const int IconSize = 16;
    private const int TextLeft = 42;
    private const int TextRight = 18;
    private const int ChevronSize = 12;
    private const int ChevronRight = 14;
    private const int ChevronGap = 24;
    private const int MaximumTextWidth = 360;
    private const int MinimumWidth = 160;

    private const string CheckMark = "\uE73E";
    private const string ChevronIcon = "\uE974";

    private readonly MenuFonts fonts;
    private readonly IReadOnlyList<MenuItem> items;
    // Where each row starts, and at the end where the list ends.
    private readonly int[] tops;

    /// <param name="minimumWidth">In pixels.</param>
    public MenuLayout(IReadOnlyList<MenuItem> items, MenuFonts fonts, int minimumWidth = 0)
    {
        this.items = items;
        this.fonts = fonts;
        tops = new int[items.Count + 1];
        Width = Math.Max(minimumWidth, fonts.Pixels(MinimumWidth));

        var top = fonts.Pixels(BorderWidth) + fonts.Pixels(ListPadding);
        for (var i = 0; i < items.Count; i++)
        {
            tops[i] = top;
            if (items[i].Kind == MenuItemKind.Separator)
            {
                top += fonts.Pixels(SeparatorHeight);
                continue;
            }
            var (width, height) = Direct2D.Measure(items[i].Text, Font(items[i]), fonts.Pixels(MaximumTextWidth));
            // Explorer's rows are this much higher than their text.
            var padding = fonts.Pixels(RowHeight - LineHeight);
            top += Math.Max(fonts.Pixels(RowHeight), (int)MathF.Round(height) + padding);
            Width = Math.Max(Width, 2 * fonts.Pixels(BorderWidth) + fonts.Pixels(TextLeft)
                + (int)MathF.Ceiling(width) + fonts.Pixels(RightSpace(items[i])));
        }
        tops[^1] = top;
        Height = top + fonts.Pixels(ListPadding) + fonts.Pixels(BorderWidth);
    }

    public int Width { get; }
    public int Height { get; }

    /// <summary>How far a submenu covers the menu it belongs to.</summary>
    public int SubmenuOverlap => fonts.Pixels(12);

    /// <summary>How far the first row is below the window's top edge.</summary>
    public int FirstRow => tops[0];

    public int RowTop(int row) => tops[row];

    /// <returns>The row at a height in the window, or null if none there can be chosen.</returns>
    public int? RowAt(int y)
    {
        for (var i = 0; i < items.Count; i++)
        {
            if (y >= tops[i] && y < tops[i + 1]) return items[i].Enabled ? i : null;
        }
        return null;
    }

    public void Draw(nint deviceContext, MenuTheme theme, int? highlighted)
    {
        Direct2D.Begin(deviceContext, Width, Height);
        Direct2D.Clear(theme.Background);
        for (var i = 0; i < items.Count; i++) DrawRow(i, theme, i == highlighted);
        Direct2D.End();
    }

    private void DrawRow(int row, MenuTheme theme, bool isHighlighted)
    {
        var item = items[row];
        var (top, bottom) = (tops[row], tops[row + 1]);
        var left = fonts.Pixels(BorderWidth);
        var right = Width - left;
        if (item.Kind == MenuItemKind.Separator)
        {
            var thickness = fonts.Pixels(1);
            var line = (top + bottom - thickness) / 2;
            Direct2D.Fill(new(left, line, right, line + thickness), 0, theme.Separator);
            return;
        }

        if (isHighlighted)
        {
            var insetX = fonts.Pixels(HighlightInsetX);
            var insetY = fonts.Pixels(HighlightInsetY);
            Direct2D.Fill(
                new(left + insetX, top + insetY, right - insetX, bottom - insetY),
                fonts.Pixels(HighlightRadius), theme.Highlight);
        }

        var color = item.Warning ? theme.Caution
            : isHighlighted ? theme.HighlightedText
            : item.Kind == MenuItemKind.Info ? theme.SecondaryText : theme.Text;
        if (Icon(item) is { } icon)
        {
            var iconLeft = left + fonts.Pixels(IconLeft);
            Direct2D.Text(icon, fonts.Icon, new(iconLeft, top, iconLeft + fonts.Pixels(IconSize), bottom), color);
        }
        // One pixel more, so that rounding cannot wrap a line that was measured to fit.
        var textRight = right - fonts.Pixels(RightSpace(item)) + 1;
        Direct2D.Text(item.Text, Font(item), new Rect(left + fonts.Pixels(TextLeft), top, textRight, bottom), color);
        if (item.Kind == MenuItemKind.Submenu)
        {
            var chevronRight = right - fonts.Pixels(ChevronRight);
            Direct2D.Text(
                ChevronIcon, fonts.Chevron,
                new(chevronRight - fonts.Pixels(ChevronSize), top, chevronRight, bottom),
                isHighlighted ? theme.HighlightedText : theme.SecondaryText);
        }
    }

    private void* Font(MenuItem item) => item.Kind == MenuItemKind.Header ? fonts.Header : fonts.Text;

    private static int RightSpace(MenuItem item) =>
        item.Kind == MenuItemKind.Submenu ? ChevronRight + ChevronSize + ChevronGap : TextRight;

    private static string? Icon(MenuItem item) => item.Id switch
    {
        _ when item.Checked => CheckMark,
        MenuItemId.Start => "\uE768",
        MenuItemId.Stop => "\uE71A",
        MenuItemId.Error => "\uE7BA",
        MenuItemId.Countdown => "\uE823",
        MenuItemId.Display => "\uE7F4",
        MenuItemId.Battery => BatteryIcon(item.Value ?? 0),
        MenuItemId.Temperature => "\uE9CA",
        _ => null,
    };

    // The font has an icon for every tenth of the charge, and the full one is elsewhere.
    private static string BatteryIcon(int percent) =>
        percent >= 95 ? "\uE83F" : ((char)('\uE850' + Math.Clamp((percent + 5) / 10, 0, 9))).ToString();
}
