using System.Runtime.InteropServices;

namespace Pokebar.DesktopPet.Interop;

/// <summary>Cursor via user32. Nunca usa ClipCursor.</summary>
public static class CursorInterop
{
    private const int VK_LBUTTON = 0x01;

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT { public int X, Y; }

    [DllImport("user32.dll")] private static extern bool GetCursorPos(out POINT p);
    [DllImport("user32.dll", EntryPoint = "SetCursorPos")] private static extern bool NativeSetCursorPos(int x, int y);
    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int vKey);

    public static bool TryGetCursorPos(out int x, out int y)
    {
        if (GetCursorPos(out var p)) { x = p.X; y = p.Y; return true; }
        x = y = 0;
        return false;
    }

    public static void SetCursorPos(int x, int y) => NativeSetCursorPos(x, y);

    public static bool IsLeftButtonDown() => (GetAsyncKeyState(VK_LBUTTON) & 0x8000) != 0;
}
