using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Movez.Core.UI;

namespace Movez.App.Desktop;

/// <summary>
/// A borderless, transparent, topmost tool window that goes exactly where it is put, in physical
/// pixels. The base of the overlay's windows and of the floating panels.
/// </summary>
/// <remarks>
/// <para>
/// WPF positions windows in device-independent pixels against the DPI of the display a window
/// happens to be on, which lands a window on a display of another scale in the wrong place.
/// Instead the frame is set with <c>SetWindowPos</c> once the window has a handle, and every
/// later move or resize Windows or WPF asks for (the <c>WM_DPICHANGED</c> rescale above all) is
/// bent back to it in <c>WM_WINDOWPOSCHANGING</c>. That is the counterpart of the Mac's
/// <c>PanelWindow.constrainFrameRect</c> override, which keeps AppKit from sliding a panel away
/// from where it was placed.
/// </para>
/// <para>
/// <c>WS_EX_TOOLWINDOW</c> keeps the window off the taskbar and out of Alt+Tab, as the Mac's
/// windows are kept out of the Dock and the app switcher.
/// </para>
/// </remarks>
public class PlacedWindow : Window
{
    private ScreenRect? frame;

    public PlacedWindow()
    {
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        Topmost = true;
        ShowActivated = false;
        SizeToContent = SizeToContent.Manual;
        WindowStartupLocation = WindowStartupLocation.Manual;
    }

    /// <summary>The window's handle, or zero before it has one.</summary>
    public IntPtr Handle => new WindowInteropHelper(this).Handle;

    /// <summary>Where the window is pinned, in physical pixels; null until it is first placed.</summary>
    public ScreenRect? Frame => frame;

    /// <summary>Pins the window to <paramref name="target"/> and moves it there now if it has a handle.</summary>
    public void Place(ScreenRect target)
    {
        frame = target;
        if (Handle == IntPtr.Zero)
        {
            // Rough DIP coordinates on the primary display's scale, so the handle is created on the
            // right display; SourceInitialized then puts it exactly where it belongs.
            Left = target.X;
            Top = target.Y;
            Width = Math.Max(1, target.Width);
            Height = Math.Max(1, target.Height);
            return;
        }
        Apply();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var handle = Handle;
        NativeWindows.AddExStyle(handle, ExtraStyles);
        HwndSource.FromHwnd(handle)?.AddHook(WndProc);
        Apply();
    }

    /// <summary>The extended styles a subclass adds to <c>WS_EX_TOOLWINDOW</c> and <c>WS_EX_TOPMOST</c>.</summary>
    protected virtual long ExtraStyles => NativeWindows.WsExToolWindow | NativeWindows.WsExTopmost;

    /// <summary>A subclass's own window messages; return non-null to answer one.</summary>
    protected virtual IntPtr? OnMessage(int message, IntPtr wParam, IntPtr lParam) => null;

    private void Apply()
    {
        if (frame is not { } target || Handle == IntPtr.Zero)
        {
            return;
        }
        _ = NativeWindows.SetWindowPos(
            Handle,
            NativeWindows.HwndTopmost,
            (int)target.X,
            (int)target.Y,
            (int)target.Width,
            (int)target.Height,
            NativeWindows.SwpNoActivate | NativeWindows.SwpNoOwnerZOrder);
    }

    private unsafe IntPtr WndProc(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message == NativeWindows.WmWindowPosChanging && frame is { } target && lParam != IntPtr.Zero)
        {
            var position = (NativeWindows.WindowPos*)lParam;
            if ((position->Flags & NativeWindows.SwpNoMove) == 0)
            {
                position->X = (int)target.X;
                position->Y = (int)target.Y;
            }
            if ((position->Flags & NativeWindows.SwpNoSize) == 0)
            {
                position->Cx = (int)target.Width;
                position->Cy = (int)target.Height;
            }
            return IntPtr.Zero;
        }
        if (OnMessage(message, wParam, lParam) is { } answer)
        {
            handled = true;
            return answer;
        }
        return IntPtr.Zero;
    }
}

/// <summary>
/// A floating window that never takes focus: showing it, and clicking its buttons, leaves the app
/// the user is typing into in front. The base of the heads-up, micro-break and toast panels, and the
/// counterpart of the Mac's non-activating <c>NSPanel</c> (DECISIONS 115).
/// </summary>
/// <remarks>
/// Three things together: <c>ShowActivated = false</c> so showing it does not activate it,
/// <c>WS_EX_NOACTIVATE</c> so Windows never makes it the foreground window, and an answer of
/// <c>MA_NOACTIVATE</c> to <c>WM_MOUSEACTIVATE</c> so a click is delivered to the button under the
/// pointer without activating the window first.
/// </remarks>
public class NonActivatingWindow : PlacedWindow
{
    public NonActivatingWindow()
    {
        Focusable = false;
    }

    protected override long ExtraStyles => base.ExtraStyles | NativeWindows.WsExNoActivate;

    /// <summary>Whether the window still carries <c>WS_EX_NOACTIVATE</c> and has not been activated: what <c>--panel-hygiene</c> checks.</summary>
    public bool IsNonActivating =>
        Handle != IntPtr.Zero && (NativeWindows.ExStyle(Handle) & NativeWindows.WsExNoActivate) != 0 && !IsActive;

    protected override IntPtr? OnMessage(int message, IntPtr wParam, IntPtr lParam) =>
        message == NativeWindows.WmMouseActivate ? new IntPtr(NativeWindows.MaNoActivate) : base.OnMessage(message, wParam, lParam);
}
