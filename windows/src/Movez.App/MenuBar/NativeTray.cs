using System.Runtime.InteropServices;

namespace Movez.App.MenuBar;

/// <summary>
/// The notification-area calls the tray icon makes. Every signature is blittable: the structures
/// carry their text in fixed buffers, as the shell lays them out.
/// </summary>
internal static unsafe partial class NativeTray
{
    public const uint NimAdd = 0;
    public const uint NimModify = 1;
    public const uint NimDelete = 2;
    public const uint NimSetVersion = 4;

    public const uint NifMessage = 0x1;
    public const uint NifIcon = 0x2;
    public const uint NifTip = 0x4;
    public const uint NifShowTip = 0x80;

    public const uint NotifyIconVersion4 = 4;

    /// <summary>The icon's callback message: <c>WM_APP + 1</c>, which nothing else in the window uses.</summary>
    public const int CallbackMessage = 0x8000 + 1;

    public const int WmContextMenu = 0x007B;
    public const int NinSelect = 0x0400;
    public const int NinKeySelect = 0x0401;

    /// <summary>How many characters the tooltip holds, its terminator included.</summary>
    public const int TipLength = 128;

    /// <summary><c>NOTIFYICONDATAW</c>, the whole Vista-and-later layout.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct NotifyIconData
    {
        public uint Size;
        public IntPtr Window;
        public uint Id;
        public uint Flags;
        public uint CallbackMessage;
        public IntPtr Icon;
        public fixed char Tip[TipLength];
        public uint State;
        public uint StateMask;
        public fixed char Info[256];
        public uint TimeoutOrVersion;
        public fixed char InfoTitle[64];
        public uint InfoFlags;
        public Guid Item;
        public IntPtr BalloonIcon;
    }

    /// <summary><c>NOTIFYICONIDENTIFIER</c>: the icon named by its window and id, never by a GUID.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct NotifyIconIdentifier
    {
        public uint Size;
        public IntPtr Window;
        public uint Id;
        public Guid Item;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct Rect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [LibraryImport("shell32.dll", EntryPoint = "Shell_NotifyIconW")]
    public static partial int ShellNotifyIcon(uint message, NotifyIconData* data);

    [LibraryImport("shell32.dll", EntryPoint = "Shell_NotifyIconGetRect")]
    public static partial int ShellNotifyIconGetRect(NotifyIconIdentifier* identifier, Rect* rect);

    [LibraryImport("user32.dll", EntryPoint = "RegisterWindowMessageW", StringMarshalling = StringMarshalling.Utf16)]
    public static partial uint RegisterWindowMessage(string name);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool SetForegroundWindow(IntPtr window);

    /// <summary>The process id <see cref="AllowSetForegroundWindow"/> takes to mean any process.</summary>
    public const uint AsfwAny = 0xFFFFFFFF;

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool AllowSetForegroundWindow(uint processId);

    /// <summary>Copies <paramref name="text"/> into a fixed buffer of <paramref name="length"/> characters, truncated and terminated.</summary>
    public static void Copy(string text, char* buffer, int length)
    {
        var count = Math.Min(text.Length, length - 1);
        for (var index = 0; index < count; index++)
        {
            buffer[index] = text[index];
        }
        buffer[count] = '\0';
    }
}
