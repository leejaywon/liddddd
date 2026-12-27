namespace Liddddd;

/// <summary>The menu's fonts in the size for one monitor.</summary>
internal sealed unsafe class MenuFonts : IDisposable
{
    private const int Regular = 400;
    private const int Semibold = 600;

    private static readonly string TextFamily =
        Direct2D.HasFont("Segoe UI Variable Text") ? "Segoe UI Variable Text" : "Segoe UI";
    // Windows 11's icon font, and the one before it with the same characters.
    private static readonly string IconFamily =
        Direct2D.HasFont("Segoe Fluent Icons") ? "Segoe Fluent Icons" : "Segoe MDL2 Assets";

    private readonly float scale;

    /// <param name="scale">Pixels for a length of 1 at 100%.</param>
    /// <param name="textScale">The user's text size. Only text and the rows that hold it grow with it.</param>
    public MenuFonts(float scale, float textScale)
    {
        this.scale = scale;
        Text = Direct2D.CreateFont(TextFamily, Regular, 14 * scale * textScale, Direct2D.Alignment.Leading);
        Header = Direct2D.CreateFont(TextFamily, Semibold, 14 * scale * textScale, Direct2D.Alignment.Leading);
        Icon = Direct2D.CreateFont(IconFamily, Regular, 16 * scale, Direct2D.Alignment.Center);
        Chevron = Direct2D.CreateFont(IconFamily, Regular, 12 * scale, Direct2D.Alignment.Center);
    }

    public void* Text { get; }
    public void* Header { get; }
    public void* Icon { get; }
    public void* Chevron { get; }

    /// <summary>Converts a length at 100% to whole pixels, so that edges stay sharp.</summary>
    public int Pixels(double length) => (int)Math.Round(length * scale);

    public void Dispose()
    {
        Direct2D.Release(Text);
        Direct2D.Release(Header);
        Direct2D.Release(Icon);
        Direct2D.Release(Chevron);
    }
}
