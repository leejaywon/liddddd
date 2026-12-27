using System.Runtime.InteropServices;

namespace Liddddd;

/// <summary>
/// The few Direct2D and DirectWrite methods the menu needs, called through their COM method tables.
/// The numbers are positions in the interfaces of d2d1.h and dwrite.h, counted from IUnknown.
/// </summary>
internal static unsafe partial class Direct2D
{
    [StructLayout(LayoutKind.Sequential)]
    public record struct Color(float R, float G, float B, float A);

    [StructLayout(LayoutKind.Sequential)]
    public record struct Rect(float Left, float Top, float Right, float Bottom);

    public enum Alignment
    {
        Leading = 0,
        Center = 2,
    }

    [StructLayout(LayoutKind.Sequential)]
    private record struct RoundedRect(Rect Rect, float RadiusX, float RadiusY);

    [StructLayout(LayoutKind.Sequential)]
    private struct RenderTargetProperties
    {
        public int Type;
        public int Format;
        public int AlphaMode;
        public float DpiX;
        public float DpiY;
        public int Usage;
        public int MinimumLevel;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct TextMetrics
    {
        public float Left, Top, Width, WidthWithTrailingSpace, Height, LayoutWidth, LayoutHeight;
        public uint MaximumBidiDepth, LineCount;
    }

    private const int RecreateTarget = unchecked((int)0x8899000C);

    private static readonly Guid D2DFactoryId = new("06152247-6f50-465a-9245-118bfd3b6007");
    private static readonly Guid DWriteFactoryId = new("b859ee5a-d838-4b5b-a2e8-1adc7d93db48");

    private static readonly void* D2DFactory = CreateD2DFactory();
    private static readonly void* DWriteFactory = CreateDWriteFactory();
    private static void* target;

    // Text

    public static bool HasFont(string family)
    {
        void* collection;
        // IDWriteFactory::GetSystemFontCollection
        Check(((delegate* unmanaged<void*, void**, int, int>)Method(DWriteFactory, 3))(DWriteFactory, &collection, 0));
        uint index;
        int exists;
        fixed (char* name = family)
        {
            // IDWriteFontCollection::FindFamilyName
            Check(((delegate* unmanaged<void*, char*, uint*, int*, int>)Method(collection, 5))(
                collection, name, &index, &exists));
        }
        Release(collection);
        return exists != 0;
    }

    /// <summary>Creates a font of a size in pixels, for vertically centred text.</summary>
    public static void* CreateFont(string family, int weight, float size, Alignment horizontal)
    {
        const int normalStyle = 0, normalStretch = 5;
        void* font;
        fixed (char* name = family, locale = "en-us")
        {
            // IDWriteFactory::CreateTextFormat
            Check(((delegate* unmanaged<void*, char*, void*, int, int, int, float, char*, void**, int>)
                Method(DWriteFactory, 15))(
                DWriteFactory, name, null, weight, normalStyle, normalStretch, size, locale, &font));
        }
        // IDWriteTextFormat::SetTextAlignment and SetParagraphAlignment
        Check(((delegate* unmanaged<void*, int, int>)Method(font, 3))(font, (int)horizontal));
        Check(((delegate* unmanaged<void*, int, int>)Method(font, 4))(font, (int)Alignment.Center));
        return font;
    }

    public static (float Width, float Height) Measure(string text, void* font, float maximumWidth)
    {
        void* layout;
        fixed (char* characters = text)
        {
            // IDWriteFactory::CreateTextLayout
            Check(((delegate* unmanaged<void*, char*, uint, void*, float, float, void**, int>)
                Method(DWriteFactory, 18))(
                DWriteFactory, characters, (uint)text.Length, font, maximumWidth, 10_000, &layout));
        }
        TextMetrics metrics;
        // IDWriteTextLayout::GetMetrics
        var result = ((delegate* unmanaged<void*, TextMetrics*, int>)Method(layout, 60))(layout, &metrics);
        Release(layout);
        Check(result);
        return (metrics.Width, metrics.Height);
    }

    // Drawing. All of it happens between Begin and End, in pixels.

    /// <summary>Starts drawing. The software renderer is quick enough for a menu and needs no graphics driver.</summary>
    public static void Begin(nint deviceContext, int width, int height)
    {
        if (target == null) target = CreateTarget();
        var area = new Native.RECT { Right = width, Bottom = height };
        // ID2D1DCRenderTarget::BindDC
        Check(((delegate* unmanaged<void*, nint, Native.RECT*, int>)Method(target, 57))(target, deviceContext, &area));
        // ID2D1RenderTarget::BeginDraw
        ((delegate* unmanaged<void*, void>)Method(target, 48))(target);
    }

    public static void End()
    {
        // ID2D1RenderTarget::EndDraw
        var result = ((delegate* unmanaged<void*, void*, void*, int>)Method(target, 49))(target, null, null);
        if (result >= 0) return;
        Release(target);
        target = null;
        if (result != RecreateTarget) Marshal.ThrowExceptionForHR(result);
    }

    // ID2D1RenderTarget::Clear
    public static void Clear(Color color) =>
        ((delegate* unmanaged<void*, Color*, void>)Method(target, 47))(target, &color);

    // ID2D1RenderTarget::FillRoundedRectangle
    public static void Fill(Rect area, float radius, Color color)
    {
        var rounded = new RoundedRect(area, radius, radius);
        var brush = CreateBrush(color);
        ((delegate* unmanaged<void*, RoundedRect*, void*, void>)Method(target, 19))(target, &rounded, brush);
        Release(brush);
    }

    // ID2D1RenderTarget::DrawText
    public static void Text(string text, void* font, Rect area, Color color)
    {
        var brush = CreateBrush(color);
        fixed (char* characters = text)
        {
            ((delegate* unmanaged<void*, char*, uint, void*, Rect*, void*, int, int, void>)Method(target, 27))(
                target, characters, (uint)text.Length, font, &area, brush, 0, 0);
        }
        Release(brush);
    }

    public static void Release(void* instance) => _ = Marshal.Release((nint)instance);

    private static void* CreateBrush(Color color)
    {
        void* brush;
        // ID2D1RenderTarget::CreateSolidColorBrush
        Check(((delegate* unmanaged<void*, Color*, void*, void**, int>)Method(target, 8))(target, &color, null, &brush));
        return brush;
    }

    private static void* CreateTarget()
    {
        const int software = 1, bgra = 87, ignoreAlpha = 3, grayscale = 2;
        var properties = new RenderTargetProperties
        {
            Type = software, Format = bgra, AlphaMode = ignoreAlpha, DpiX = 96, DpiY = 96,
        };
        void* created;
        // ID2D1Factory::CreateDCRenderTarget
        Check(((delegate* unmanaged<void*, RenderTargetProperties*, void**, int>)Method(D2DFactory, 16))(
            D2DFactory, &properties, &created));
        // ID2D1RenderTarget::SetTextAntialiasMode, as in Windows' own menus
        ((delegate* unmanaged<void*, int, void>)Method(created, 34))(created, grayscale);
        return created;
    }

    private static void* CreateD2DFactory()
    {
        const int singleThreaded = 0;
        var id = D2DFactoryId;
        void* factory;
        Check(D2D1CreateFactory(singleThreaded, &id, null, &factory));
        return factory;
    }

    private static void* CreateDWriteFactory()
    {
        const int shared = 0;
        var id = DWriteFactoryId;
        void* factory;
        Check(DWriteCreateFactory(shared, &id, &factory));
        return factory;
    }

    private static void* Method(void* instance, int position) => (*(void***)instance)[position];

    private static void Check(int result) => Marshal.ThrowExceptionForHR(result);

    [LibraryImport("d2d1")]
    private static partial int D2D1CreateFactory(int type, Guid* id, void* options, void** factory);

    [LibraryImport("dwrite")]
    private static partial int DWriteCreateFactory(int type, Guid* id, void** factory);
}
