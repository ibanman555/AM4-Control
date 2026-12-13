using System;
using System.Runtime.InteropServices;

// Deliver a left click to Edit's own window, including an unnamed modal popup.
// This also works when Virtual Plus covers the editor, without moving the mouse.
public static class AM4TunerMouse
{
    [StructLayout(LayoutKind.Sequential)]
    public struct Point { public int X, Y; }

    [DllImport("user32.dll")] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
    [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern int GetWindowTextLength(IntPtr window);
    [DllImport("user32.dll")] static extern bool ScreenToClient(IntPtr window, ref Point p);
    [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr window, ref Point p);
    [DllImport("user32.dll")] static extern IntPtr ChildWindowFromPointEx(IntPtr parent, Point point, uint flags);
    [DllImport("user32.dll")] static extern IntPtr GetLastActivePopup(IntPtr window);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window, out int processId);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr window, uint message, IntPtr wp, IntPtr lp);
    [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr window, out Rect rect);
    [StructLayout(LayoutKind.Sequential)]
    struct Rect { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr window);

    // Windows PowerShell may be inside a blocked UIA call when Node dies.
    public static void WatchOwner(int pid) {
        var parent = System.Diagnostics.Process.GetProcessById(pid);
        var watch = new System.Threading.Thread(delegate() {
            parent.WaitForExit();
            Environment.Exit(0);
        });
        watch.IsBackground = true;
        watch.Start();
    }

    public static Point ClientPoint(IntPtr window, int x, int y)
    {
        Point p = new Point { X=x, Y=y };
        IntPtr old = SetThreadDpiAwarenessContext(new IntPtr(-4));
        try {
            if (!ScreenToClient(window, ref p)) throw new InvalidOperationException("Editor window moved.");
            return p;
        } finally { if (old != IntPtr.Zero) SetThreadDpiAwarenessContext(old); }
    }

    public static void Click(IntPtr editor, Point point, int processId)
    {
        IntPtr old = SetThreadDpiAwarenessContext(new IntPtr(-4));
        try { ClickClient(editor, point, processId); }
        finally { if (old != IntPtr.Zero) SetThreadDpiAwarenessContext(old); }
    }

    static void ClickClient(IntPtr editor, Point point, int processId)
    {
        IntPtr window = editor;
        IntPtr popup = GetLastActivePopup(editor);
        int owner;
        GetWindowThreadProcessId(popup, out owner);
        if (popup != IntPtr.Zero && popup != editor && owner == processId && IsWindowVisible(popup))
        {
            if (GetWindowTextLength(popup) != 0) return;
            // An unrelated modal dialog (save confirmation, settings, etc.)
            // must never receive a synthetic click. Use the toolbar point only
            // if the popup actually covers it.
            if (!ClientToScreen(editor, ref point) || !ScreenToClient(popup, ref point)) return;
            Rect rect;
            if (!GetClientRect(popup, out rect) || point.X < 0 || point.Y < 0 ||
                point.X >= rect.Right || point.Y >= rect.Bottom) return;
            window = popup;
        }
        while (true)
        {
            IntPtr child = ChildWindowFromPointEx(window, point, 7);
            if (child == IntPtr.Zero || child == window) break;
            if (!ClientToScreen(window, ref point) || !ScreenToClient(child, ref point)) return;
            window = child;
        }
        GetWindowThreadProcessId(window, out owner);
        if (owner != processId) return;
        IntPtr position = new IntPtr((point.X & 65535) | ((point.Y & 65535) << 16));
        PostMessage(window, 0x0201, new IntPtr(1), position);
        PostMessage(window, 0x0202, IntPtr.Zero, position);
    }
}
