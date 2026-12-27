using Microsoft.Win32;
using Color = Liddddd.Direct2D.Color;

namespace Liddddd;

/// <summary>
/// The menu's colours. The dark ones are measured from Explorer's context menu, and the light ones
/// come from Windows 11's design colours.
/// </summary>
internal sealed record MenuTheme(
    bool IsDark,
    Color Background,
    Color Border,
    Color Highlight,
    Color Separator,
    Color Text,
    Color SecondaryText,
    Color Caution,
    Color HighlightedText)
{
    private const string Personalize = @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
    private const string Accessibility = @"HKEY_CURRENT_USER\Software\Microsoft\Accessibility";

    private static readonly MenuTheme Dark = new(
        IsDark: true,
        Background: Rgb(0x2B2B2B),
        Border: Rgb(0x3A3A3A),
        Highlight: Rgb(0x373737),
        Separator: Rgb(0x3C3C3C),
        Text: Rgb(0xFFFFFF),
        SecondaryText: Rgb(0xCFCFCF),
        Caution: Rgb(0xFFB900),
        HighlightedText: Rgb(0xFFFFFF));

    private static readonly MenuTheme Light = new(
        IsDark: false,
        Background: Rgb(0xF9F9F9),
        Border: Rgb(0xDDDDDD),
        Highlight: Rgb(0xF0F0F0),
        Separator: Rgb(0xEAEAEA),
        Text: Rgb(0x1B1B1B),
        SecondaryText: Rgb(0x5F5F5F),
        Caution: Rgb(0x9D5D00),
        HighlightedText: Rgb(0x1B1B1B));

    /// <summary>Follows the theme for apps, or the colours of a contrast theme.</summary>
    public static MenuTheme Current() =>
        Development.IsLightTheme is not { } isLight && IsHighContrast() ? HighContrast()
        : Development.IsLightTheme ?? Registry.GetValue(Personalize, "AppsUseLightTheme", 1) is not 0 ? Light : Dark;

    /// <summary>The user's text size from the accessibility settings, from 1 to 2.25.</summary>
    public static float TextScale() =>
        Registry.GetValue(Accessibility, "TextScaleFactor", 100) is int percent ? Math.Clamp(percent, 100, 225) / 100f : 1;

    private static unsafe bool IsHighContrast()
    {
        var contrast = new Native.HIGHCONTRASTW { cbSize = (uint)sizeof(Native.HIGHCONTRASTW) };
        return Native.SystemParametersInfoW(Native.SPI_GETHIGHCONTRAST, contrast.cbSize, &contrast, 0) != 0
            && (contrast.dwFlags & Native.HCF_HIGHCONTRASTON) != 0;
    }

    private static MenuTheme HighContrast()
    {
        var text = SystemColor(Native.COLOR_MENUTEXT);
        return new(
            IsDark: false,
            Background: SystemColor(Native.COLOR_MENU),
            Border: text,
            Highlight: SystemColor(Native.COLOR_HIGHLIGHT),
            Separator: text,
            Text: text,
            SecondaryText: text,
            Caution: text,
            HighlightedText: SystemColor(Native.COLOR_HIGHLIGHTTEXT));
    }

    private static Color SystemColor(int index)
    {
        var bgr = Native.GetSysColor(index);
        return new((bgr & 0xFF) / 255f, (bgr >> 8 & 0xFF) / 255f, (bgr >> 16 & 0xFF) / 255f, 1);
    }

    private static Color Rgb(int rgb) => new((rgb >> 16) / 255f, (rgb >> 8 & 0xFF) / 255f, (rgb & 0xFF) / 255f, 1);
}
