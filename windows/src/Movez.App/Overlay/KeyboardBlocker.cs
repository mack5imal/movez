using System.Runtime.InteropServices;
using System.Windows.Threading;
using Movez.App.Desktop;

namespace Movez.App.Overlay;

/// <summary>
/// While a break is on screen, keeps every keystroke from reaching the app underneath, whether or
/// not Windows let the overlay take the foreground (DECISIONS 113).
/// </summary>
/// <remarks>
/// <para>
/// The Mac's overlay is a key window whose local key monitor swallows every key. Windows cannot
/// promise a background app the foreground at all, so the overlay asks for it and, behind that, a
/// <c>WH_KEYBOARD_LL</c> hook swallows each key event unless an overlay window is the foreground
/// window. When one is, the key goes to the overlay, which swallows it itself; when none is, the
/// key never reaches anyone, and the overlay still acts on it (→, Return, Space) through
/// <see cref="KeyPressed"/>, so the keyboard works the same either way.
/// </para>
/// <para>
/// Windows reserves Ctrl+Alt+Del and Win+L, which no hook can see. The Windows keys and the Ctrl
/// and Shift modifiers always pass, down and up, and so does Esc while Ctrl and Shift are held, so
/// Task Manager (Ctrl+Shift+Esc) and the Start menu stay reachable: a break must never be the thing
/// between a user and a hung PC. Modifiers alone type nothing, so letting them through leaks no
/// text. A key that passes is neither counted in <see cref="Swallowed"/> nor raised through
/// <see cref="KeyPressed"/>. A held key repeats; it is swallowed like every other key, but acted
/// on once, as on the Mac.
/// </para>
/// <para>
/// A low-level hook runs on the thread that installed it, which is the WPF UI thread, so the
/// callback only reads state and posts work to the dispatcher: a hook that takes longer than
/// Windows' <c>LowLevelHooksTimeout</c> is quietly removed. There is one hook per process, removed
/// by <see cref="Remove"/>, by <see cref="Dispose"/>, and by <see cref="RemoveAll"/>, which the
/// controller calls on process exit and on an unhandled exception.
/// </para>
/// </remarks>
internal sealed unsafe class KeyboardBlocker : IDisposable
{
    private const uint VkShift = 0x10;
    private const uint VkControl = 0x11;
    private const uint VkEscape = 0x1B;
    private const uint VkLWin = 0x5B;
    private const uint VkRWin = 0x5C;
    private const uint VkLShift = 0xA0;
    private const uint VkRShift = 0xA1;
    private const uint VkLControl = 0xA2;
    private const uint VkRControl = 0xA3;

    private static readonly Lock Gate = new();
    private static KeyboardBlocker? installed;

    private readonly Func<bool> overlayIsForeground;
    private readonly Dispatcher dispatcher;
    private readonly HashSet<uint> held = [];
    private IntPtr hook;

    public KeyboardBlocker(Func<bool> overlayIsForeground, Dispatcher dispatcher)
    {
        this.overlayIsForeground = overlayIsForeground;
        this.dispatcher = dispatcher;
    }

    /// <summary>A key went down (not a repeat) while no overlay window had the foreground: its virtual-key code.</summary>
    public event Action<int>? KeyPressed;

    public bool IsInstalled => hook != IntPtr.Zero;

    /// <summary>How many key events the hook has swallowed since it was installed.</summary>
    public int Swallowed { get; private set; }

    /// <summary>Whether any blocker in this process holds a hook: what <c>--overlay-hygiene</c> checks after a break.</summary>
    public static bool AnyInstalled
    {
        get
        {
            lock (Gate)
            {
                return installed is not null;
            }
        }
    }

    /// <summary>Installs the hook. Throws when Windows refuses it, so a break never runs believing it is protected.</summary>
    public void Install()
    {
        lock (Gate)
        {
            if (IsInstalled)
            {
                return;
            }
            installed?.RemoveLocked();
            Swallowed = 0;
            held.Clear();
            hook = NativeWindows.SetWindowsHookEx(NativeWindows.WhKeyboardLl, &Callback, NativeWindows.GetModuleHandle(IntPtr.Zero), 0);
            if (hook == IntPtr.Zero)
            {
                throw new InvalidOperationException($"SetWindowsHookEx(WH_KEYBOARD_LL) failed with error {Marshal.GetLastPInvokeError()}");
            }
            installed = this;
        }
    }

    public void Remove()
    {
        lock (Gate)
        {
            RemoveLocked();
        }
    }

    /// <summary>Removes whichever hook this process holds. Safe from any thread, and at process exit.</summary>
    public static void RemoveAll()
    {
        lock (Gate)
        {
            installed?.RemoveLocked();
        }
    }

    public void Dispose() => Remove();

    private void RemoveLocked()
    {
        if (hook != IntPtr.Zero)
        {
            _ = NativeWindows.UnhookWindowsHookEx(hook);
            hook = IntPtr.Zero;
        }
        held.Clear();
        if (installed == this)
        {
            installed = null;
        }
    }

    [UnmanagedCallersOnly]
    private static IntPtr Callback(int code, IntPtr wParam, IntPtr lParam)
    {
        var blocker = installed;
        try
        {
            if (code >= 0 && blocker is not null && lParam != IntPtr.Zero && blocker.Swallows(unchecked((int)(long)wParam), *(NativeWindows.KbdLlHookStruct*)lParam))
            {
                return new IntPtr(1);
            }
        }
#pragma warning disable CA1031 // An exception must never escape into Windows' input thread; the key is let through instead.
        catch (Exception)
#pragma warning restore CA1031
        {
        }
        return NativeWindows.CallNextHookEx(blocker?.hook ?? IntPtr.Zero, code, wParam, lParam);
    }

    private bool Swallows(int message, NativeWindows.KbdLlHookStruct key)
    {
        var down = message is NativeWindows.WmKeyDown or NativeWindows.WmSysKeyDown;
        var up = message is NativeWindows.WmKeyUp or NativeWindows.WmSysKeyUp;
        if (!down && !up)
        {
            return false;
        }
        var repeat = down && held.Contains(key.VkCode);
        // The held set is kept from the hook's own events: a swallowed key never reaches
        // GetAsyncKeyState, so Windows' idea of what is held would be wrong.
        if (down)
        {
            held.Add(key.VkCode);
        }
        else
        {
            held.Remove(key.VkCode);
        }

        if (overlayIsForeground() || AlwaysPasses(key.VkCode) || IsTaskManagerChord(key.VkCode))
        {
            return false;
        }
        Swallowed += 1;
        if (down && !repeat && KeyPressed is { } pressed)
        {
            var virtualKey = (int)key.VkCode;
            _ = dispatcher.BeginInvoke(() => pressed(virtualKey));
        }
        return true;
    }

    /// <summary>
    /// The Windows keys and the Ctrl and Shift modifiers are never swallowed: on their own they type
    /// nothing, and swallowing them would keep the Start menu and Ctrl+Shift+Esc out of reach.
    /// </summary>
    internal static bool AlwaysPasses(uint virtualKey) =>
        virtualKey is VkLWin or VkRWin or VkShift or VkControl or VkLShift or VkRShift or VkLControl or VkRControl;

    private bool IsTaskManagerChord(uint virtualKey) =>
        virtualKey == VkEscape
        && (held.Contains(VkControl) || held.Contains(VkLControl) || held.Contains(VkRControl))
        && (held.Contains(VkShift) || held.Contains(VkLShift) || held.Contains(VkRShift));
}
