using System.Runtime.InteropServices;

namespace Liddddd;

/// <summary>
/// Tells screen readers about the menu. The menu's window has no rows that they could explore, so
/// its name says what is selected.
/// </summary>
internal static unsafe class ScreenReader
{
    private const int CLSCTX_INPROC_SERVER = 1;
    private const int ROLE_SYSTEM_MENUPOPUP = 11;
    private const int ROLE_SYSTEM_MENUITEM = 12;
    private const short VT_I4 = 3;

    [StructLayout(LayoutKind.Explicit, Size = 24)]
    private struct VARIANT
    {
        [FieldOffset(0)] public short vt;
        [FieldOffset(8)] public int lVal;
    }

    private static readonly void* Annotations = CreateAnnotations();

    public static void Announce(nint window, string text, bool isMenuItem)
    {
        _ = Native.SetWindowTextW(window, text);
        if (Annotations != null)
        {
            var role = new Guid("cb905ff2-7bd1-4c05-b3c8-e6c241364d70");
            var value = new VARIANT { vt = VT_I4, lVal = isMenuItem ? ROLE_SYSTEM_MENUITEM : ROLE_SYSTEM_MENUPOPUP };
            // IAccPropServices::SetHwndProp
            _ = ((delegate* unmanaged<void*, nint, int, int, Guid, VARIANT, int>)(*(void***)Annotations)[6])(
                Annotations, window, Native.OBJID_CLIENT, 0, role, value);
        }
        Native.NotifyWinEvent(Native.EVENT_OBJECT_FOCUS, window, Native.OBJID_CLIENT, 0);
    }

    /// <returns>Null if it is not available. Screen readers then do not learn that this is a menu.</returns>
    private static void* CreateAnnotations()
    {
        var type = new Guid("b5f8350b-0548-48b1-a6ee-88bd00b4a5e7");
        var id = new Guid("6e26e776-04f0-495d-80e4-3330352e3169");
        void* services;
        return Native.CoCreateInstance(&type, 0, CLSCTX_INPROC_SERVER, &id, &services) >= 0 ? services : null;
    }
}
