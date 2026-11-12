using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace MKPlayer;

internal sealed class VideoHost : HwndHost
{
    public nint Window { get; private set; }
    public event Action? DoubleClick;
    protected override HandleRef BuildWindowCore(HandleRef parent)
    {
        Window = CreateWindowEx(0, "STATIC", null, 0x56000104, 0, 0, 1, 1, parent.Handle, 0, 0, 0);
        if (Window == 0) throw new System.ComponentModel.Win32Exception();
        return new(this, Window);
    }

    protected override nint WndProc(nint hwnd, int msg, nint wParam, nint lParam, ref bool handled)
    {
        if (msg == 0x203) DoubleClick?.Invoke();
        return base.WndProc(hwnd, msg, wParam, lParam, ref handled);
    }

    protected override void DestroyWindowCore(HandleRef hwnd) => DestroyWindow(hwnd.Handle);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern nint CreateWindowEx(int exStyle, string type, string? title, int style, int x, int y, int w, int h, nint parent, nint menu, nint instance, nint param);
    [DllImport("user32.dll")] private static extern bool DestroyWindow(nint hwnd);
}
