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

    [StructLayout(LayoutKind.Sequential)]
    struct GuiThreadInfo { public int size; public uint flags; public IntPtr active, focus, capture, menuOwner, moveSize, caret; public Rect caretRect; }
    [DllImport("user32.dll")] static extern bool GetGUIThreadInfo(uint thread, ref GuiThreadInfo info);
    [DllImport("user32.dll")] static extern bool IsChild(IntPtr parent, IntPtr child);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint MapVirtualKey(uint code, uint mapType);
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);

    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr window);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr window);
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point p);
    [DllImport("user32.dll")] static extern bool GetCursorPos(out Point p);
    [DllImport("user32.dll")] static extern bool SetCursorPos(int x,int y);
    [DllImport("user32.dll", SetLastError=true)] static extern uint SendInput(uint count, Input[] inputs, int size);
    [StructLayout(LayoutKind.Sequential)] struct MouseInput { public int dx,dy; public uint data,flags,time; public UIntPtr extra; }
    [StructLayout(LayoutKind.Sequential)] struct KeyInput { public ushort vk,scan; public uint flags,time; public UIntPtr extra; }
    [StructLayout(LayoutKind.Explicit)] struct InputUnion { [FieldOffset(0)] public MouseInput mouse; [FieldOffset(0)] public KeyInput key; }
    [StructLayout(LayoutKind.Sequential)] struct Input { public uint type; public InputUnion data; }
    static bool OwnedByEditor(IntPtr window,IntPtr editor,int processId) {
        int owner; return window!=IntPtr.Zero && GetWindowThreadProcessId(window,out owner)!=0 && owner==processId && (window==editor || IsChild(editor,window));
    }
    public static bool TypeWindowReady(IntPtr editor, int processId) {
        if (!OwnedByEditor(editor,editor,processId) || GetForegroundWindow()!=editor || IsIconic(editor)) return false;
        IntPtr popup=GetLastActivePopup(editor);
        return popup==IntPtr.Zero || popup==editor || !IsWindowVisible(popup);
    }
    public static bool ActivateTypeWindow(IntPtr editor,int processId) {
        if (!OwnedByEditor(editor,editor,processId) || IsIconic(editor)) return false;
        if (GetForegroundWindow()!=editor) { SetForegroundWindow(editor); System.Threading.Thread.Sleep(50); }
        return TypeWindowReady(editor,processId);
    }
    static bool ModifiersClear() { return GetAsyncKeyState(0x10)>=0 && GetAsyncKeyState(0x11)>=0 && GetAsyncKeyState(0x12)>=0 && GetAsyncKeyState(0x5B)>=0 && GetAsyncKeyState(0x5C)>=0; }
    public static bool TypeHeaderClick(IntPtr editor,int processId,int x,int y) {
        IntPtr old=SetThreadDpiAwarenessContext(new IntPtr(-4));
        Point saved;
        try {
            if (!TypeWindowReady(editor,processId) || !ModifiersClear() || GetAsyncKeyState(1)<0 || GetAsyncKeyState(2)<0 || !GetCursorPos(out saved)) return false;
            Point target=new Point{X=x,Y=y};
            if (!OwnedByEditor(WindowFromPoint(target),editor,processId) || !SetCursorPos(x,y)) return false;
            try {
                if (!TypeWindowReady(editor,processId) || !OwnedByEditor(WindowFromPoint(target),editor,processId)) return false;
                Input down=new Input(); down.data.mouse.flags=0x0002;
                Input up=new Input(); up.data.mouse.flags=0x0004;
                uint sent=SendInput(2,new Input[]{down,up},Marshal.SizeOf(typeof(Input)));
                if(sent==1) SendInput(1,new Input[]{up},Marshal.SizeOf(typeof(Input)));
                System.Threading.Thread.Sleep(35);
                return sent==2;
            } finally { SetCursorPos(saved.X,saved.Y); }
        } finally { if(old!=IntPtr.Zero) SetThreadDpiAwarenessContext(old); }
    }
    public static bool TypeArrow(IntPtr editor,int processId,int direction) {
        if ((direction!=1 && direction!=-1) || !TypeWindowReady(editor,processId) || !ModifiersClear()) return false;
        int owner; uint thread=GetWindowThreadProcessId(editor,out owner);
        GuiThreadInfo info=new GuiThreadInfo();info.size=Marshal.SizeOf(typeof(GuiThreadInfo));
        if (!GetGUIThreadInfo(thread,ref info) || (info.flags & 0x1E)!=0 || !OwnedByEditor(info.focus,editor,processId)) return false;
        ushort key=(ushort)(direction>0?0x28:0x26);
        Input down=new Input();down.type=1;down.data.key.vk=key;down.data.key.flags=1;
        Input up=down;up.data.key.flags=3;
        uint sent=SendInput(2,new Input[]{down,up},Marshal.SizeOf(typeof(Input)));
        if(sent==1) SendInput(1,new Input[]{up},Marshal.SizeOf(typeof(Input)));
        return sent==2;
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
