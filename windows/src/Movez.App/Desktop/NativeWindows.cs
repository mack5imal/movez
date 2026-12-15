using System.Runtime.InteropServices;

namespace Movez.App.Desktop;

/// <summary>
/// The Win32 calls the overlay, the panels and their hygiene harnesses make. Every signature is
/// blittable. Attaching thread input queues is deliberately absent: it is banned (DECISIONS 113).
/// </summary>
internal static unsafe partial class NativeWindows
{
    public const int GwlExStyle = -20;
    public const long WsExTopmost = 0x00000008;
    public const long WsExToolWindow = 0x00000080;
    public const long WsExNoActivate = 0x08000000;

    public const uint SwpNoSize = 0x0001;
    public const uint SwpNoMove = 0x0002;
    public const uint SwpNoZOrder = 0x0004;
    public const uint SwpNoActivate = 0x0010;
    public const uint SwpShowWindow = 0x0040;
    public const uint SwpNoOwnerZOrder = 0x0200;

    public static readonly IntPtr HwndTopmost = new(-1);

    public const int WmWindowPosChanging = 0x0046;
    public const int WmDisplayChange = 0x007E;
    public const int WmMouseActivate = 0x0021;
    public const int WmDpiChanged = 0x02E0;
    public const int MaNoActivate = 3;

    public const int WmClose = 0x0010;
    public const int WmKeyDown = 0x0100;
    public const int WmKeyUp = 0x0101;
    public const int WmChar = 0x0102;
    public const int WmSysKeyDown = 0x0104;
    public const int WmSysKeyUp = 0x0105;
    public const int WmSysChar = 0x0106;

    public const int WhKeyboardLl = 13;
    public const uint LlkhfInjected = 0x00000010;

    public const uint InputMouse = 0;
    public const uint InputKeyboard = 1;
    public const uint KeyEventFKeyUp = 0x0002;
    public const uint MouseEventFLeftDown = 0x0002;
    public const uint MouseEventFLeftUp = 0x0004;

    public const uint EsContinuous = 0x80000000;
    public const uint EsDisplayRequired = 0x00000002;

    public const int GaRoot = 2;
    public const int MdtEffectiveDpi = 0;
    public const uint MonitorInfoFPrimary = 1;

    [StructLayout(LayoutKind.Sequential)]
    public struct Rect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct Point
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct MonitorInfo
    {
        public uint Size;
        public Rect Monitor;
        public Rect Work;
        public uint Flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct WindowPos
    {
        public IntPtr Hwnd;
        public IntPtr HwndInsertAfter;
        public int X;
        public int Y;
        public int Cx;
        public int Cy;
        public uint Flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct KbdLlHookStruct
    {
        public uint VkCode;
        public uint ScanCode;
        public uint Flags;
        public uint Time;
        public UIntPtr ExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct MouseInput
    {
        public int Dx;
        public int Dy;
        public uint MouseData;
        public uint Flags;
        public uint Time;
        public UIntPtr ExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct KeybdInput
    {
        public ushort Vk;
        public ushort Scan;
        public uint Flags;
        public uint Time;
        public UIntPtr ExtraInfo;
    }

    /// <summary>The union inside <c>INPUT</c>; sequential layout around it aligns it as Windows does on every architecture.</summary>
    [StructLayout(LayoutKind.Explicit)]
    public struct InputUnion
    {
        [FieldOffset(0)]
        public MouseInput Mouse;

        [FieldOffset(0)]
        public KeybdInput Keyboard;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct Input
    {
        public uint Type;
        public InputUnion Union;
    }

    [LibraryImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    public static partial IntPtr GetWindowLongPtr(IntPtr window, int index);

    [LibraryImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    public static partial IntPtr SetWindowLongPtr(IntPtr window, int index, IntPtr value);

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool SetWindowPos(IntPtr window, IntPtr insertAfter, int x, int y, int width, int height, uint flags);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool SetForegroundWindow(IntPtr window);

    [LibraryImport("user32.dll")]
    public static partial IntPtr GetForegroundWindow();

    [LibraryImport("user32.dll")]
    public static partial uint GetWindowThreadProcessId(IntPtr window, out uint processId);

    [LibraryImport("user32.dll")]
    public static partial IntPtr GetAncestor(IntPtr window, int flags);

    [LibraryImport("user32.dll")]
    public static partial IntPtr WindowFromPoint(Point point);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GetWindowRect(IntPtr window, out Rect rect);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool IsWindowVisible(IntPtr window);

    [LibraryImport("user32.dll", EntryPoint = "PostMessageW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool PostMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam);

    [LibraryImport("user32.dll", SetLastError = true)]
    public static partial uint SendInput(uint count, Input* inputs, int size);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GetCursorPos(out Point point);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool SetCursorPos(int x, int y);

    [LibraryImport("user32.dll", EntryPoint = "SetWindowsHookExW", SetLastError = true)]
    public static partial IntPtr SetWindowsHookEx(int hookId, delegate* unmanaged<int, IntPtr, IntPtr, IntPtr> callback, IntPtr module, uint threadId);

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool UnhookWindowsHookEx(IntPtr hook);

    [LibraryImport("user32.dll")]
    public static partial IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr wParam, IntPtr lParam);

    [LibraryImport("kernel32.dll", EntryPoint = "GetModuleHandleW")]
    public static partial IntPtr GetModuleHandle(IntPtr moduleName);

    [LibraryImport("kernel32.dll")]
    public static partial uint SetThreadExecutionState(uint flags);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool EnumDisplayMonitors(IntPtr dc, IntPtr clip, delegate* unmanaged<IntPtr, IntPtr, Rect*, IntPtr, int> callback, IntPtr data);

    [LibraryImport("user32.dll", EntryPoint = "GetMonitorInfoW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);

    [LibraryImport("shcore.dll")]
    public static partial int GetDpiForMonitor(IntPtr monitor, int type, out uint dpiX, out uint dpiY);

    /// <summary>The window's extended style bits.</summary>
    public static long ExStyle(IntPtr window) => (long)GetWindowLongPtr(window, GwlExStyle);

    /// <summary>Adds <paramref name="bits"/> to the window's extended style.</summary>
    public static void AddExStyle(IntPtr window, long bits) =>
        SetWindowLongPtr(window, GwlExStyle, new IntPtr(ExStyle(window) | bits));

    /// <summary>The process that owns <paramref name="window"/>, or 0 for none.</summary>
    public static uint ProcessOf(IntPtr window)
    {
        if (window == IntPtr.Zero)
        {
            return 0;
        }
        _ = GetWindowThreadProcessId(window, out var processId);
        return processId;
    }

    /// <summary>Sends <paramref name="inputs"/> through <c>SendInput</c>, returning how many Windows took.</summary>
    public static uint Send(ReadOnlySpan<Input> inputs)
    {
        fixed (Input* pointer = inputs)
        {
            return SendInput((uint)inputs.Length, pointer, sizeof(Input));
        }
    }

    /// <summary>A key press and release of <paramref name="virtualKey"/>, tagged with <paramref name="extraInfo"/>.</summary>
    public static Input[] KeyTap(ushort virtualKey, nuint extraInfo = 0) =>
    [
        new Input { Type = InputKeyboard, Union = new InputUnion { Keyboard = new KeybdInput { Vk = virtualKey, ExtraInfo = extraInfo } } },
        new Input { Type = InputKeyboard, Union = new InputUnion { Keyboard = new KeybdInput { Vk = virtualKey, Flags = KeyEventFKeyUp, ExtraInfo = extraInfo } } },
    ];

    /// <summary>A left click wherever the pointer is.</summary>
    public static Input[] LeftClick() =>
    [
        new Input { Type = InputMouse, Union = new InputUnion { Mouse = new MouseInput { Flags = MouseEventFLeftDown } } },
        new Input { Type = InputMouse, Union = new InputUnion { Mouse = new MouseInput { Flags = MouseEventFLeftUp } } },
    ];
}
