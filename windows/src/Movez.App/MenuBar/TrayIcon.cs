using System.Windows.Interop;
using Movez.Core.UI;

namespace Movez.App.MenuBar;

/// <summary>
/// Movez's icon in the notification area: the Windows counterpart of the Mac's menu-bar item
/// (DECISIONS 116). A thin wrapper over <c>Shell_NotifyIcon</c> rather than a package, so the
/// icon's identity (its window and id) is ours to hand to <c>Shell_NotifyIconGetRect</c>, which is
/// how the flyout finds where to open.
/// </summary>
/// <remarks>
/// The icon is identified by window and id, never by a GUID: Windows ties a GUID identity to the
/// exe's path, and an unsigned exe that is moved would then fail to register its icon. The window
/// is hidden and top-level rather than message-only, because only a top-level window hears the
/// <c>TaskbarCreated</c> broadcast that says Explorer restarted and every icon has to be added again.
/// Left click, right click and Enter on the focused icon all do the same thing, open the flyout, as
/// a click on the Mac's menu-bar item does; there is no separate context menu.
/// </remarks>
public sealed unsafe class TrayIcon : IDisposable
{
    /// <summary>The icon's id within its window: Movez has one icon.</summary>
    public const uint IconId = 1;

    private readonly HwndSource source;
    private readonly uint taskbarCreated;
    private System.Drawing.Icon icon;
    private string tip;
    private bool disposed;

    public TrayIcon(System.Drawing.Icon icon, string tip)
    {
        ArgumentNullException.ThrowIfNull(icon);
        ArgumentNullException.ThrowIfNull(tip);
        this.icon = icon;
        this.tip = tip;
        source = new HwndSource(new HwndSourceParameters("MovezTray")
        {
            WindowStyle = 0,
            ExtendedWindowStyle = 0x00000080,
            Width = 0,
            Height = 0,
        });
        source.AddHook(Hook);
        taskbarCreated = NativeTray.RegisterWindowMessage("TaskbarCreated");
        Add();
    }

    /// <summary>Raised on the UI thread when the icon is clicked, right-clicked or chosen with the keyboard.</summary>
    public event EventHandler? Invoked;

    /// <summary>The window the icon belongs to.</summary>
    public IntPtr Handle => source.Handle;

    /// <summary>Whether the shell accepted the icon the last time it was added.</summary>
    public bool IsAdded { get; private set; }

    /// <summary>How many times the icon was added, Explorer restarts included; the smoke run reads it.</summary>
    public int AddCount { get; private set; }

    /// <summary>Replaces the picture and the tooltip. The previous picture is disposed once the shell has the new one.</summary>
    public void Update(System.Drawing.Icon newIcon, string newTip)
    {
        ArgumentNullException.ThrowIfNull(newIcon);
        ArgumentNullException.ThrowIfNull(newTip);
        var previous = icon;
        icon = newIcon;
        tip = newTip;
        var data = Data(NativeTray.NifIcon | NativeTray.NifTip | NativeTray.NifShowTip);
        _ = NativeTray.ShellNotifyIcon(NativeTray.NimModify, &data);
        if (!ReferenceEquals(previous, newIcon))
        {
            previous.Dispose();
        }
    }

    /// <summary>
    /// The icon's rectangle on the desktop in physical pixels, or null when the shell cannot say,
    /// as when the icon is hidden in the overflow area.
    /// </summary>
    public ScreenRect? Rect()
    {
        var identifier = new NativeTray.NotifyIconIdentifier
        {
            Size = (uint)sizeof(NativeTray.NotifyIconIdentifier),
            Window = Handle,
            Id = IconId,
        };
        NativeTray.Rect rect;
        if (NativeTray.ShellNotifyIconGetRect(&identifier, &rect) != 0 || rect.Right <= rect.Left || rect.Bottom <= rect.Top)
        {
            return null;
        }
        return new ScreenRect(rect.Left, rect.Top, rect.Right - rect.Left, rect.Bottom - rect.Top);
    }

    /// <summary>
    /// Gives the icon's window the foreground before a flyout opens, as the shell's documentation
    /// asks of a notification-area popup, so the flyout can take focus and close when it loses it.
    /// </summary>
    public void TakeForeground() => _ = NativeTray.SetForegroundWindow(Handle);

    public void Dispose()
    {
        if (disposed)
        {
            return;
        }
        disposed = true;
        var data = Data(0);
        _ = NativeTray.ShellNotifyIcon(NativeTray.NimDelete, &data);
        source.RemoveHook(Hook);
        source.Dispose();
        icon.Dispose();
    }

    private void Add()
    {
        var data = Data(NativeTray.NifMessage | NativeTray.NifIcon | NativeTray.NifTip | NativeTray.NifShowTip);
        IsAdded = NativeTray.ShellNotifyIcon(NativeTray.NimAdd, &data) != 0;
        if (!IsAdded)
        {
            return;
        }
        AddCount += 1;
        // Version 4 reports a click as NIN_SELECT and a right click as WM_CONTEXTMENU, and Enter or
        // Space on the focused icon as NIN_KEYSELECT, so the keyboard reaches the flyout too.
        data.TimeoutOrVersion = NativeTray.NotifyIconVersion4;
        _ = NativeTray.ShellNotifyIcon(NativeTray.NimSetVersion, &data);
    }

    private NativeTray.NotifyIconData Data(uint flags)
    {
        var data = new NativeTray.NotifyIconData
        {
            Size = (uint)sizeof(NativeTray.NotifyIconData),
            Window = Handle,
            Id = IconId,
            Flags = flags,
            CallbackMessage = NativeTray.CallbackMessage,
            Icon = icon.Handle,
        };
        NativeTray.Copy(tip, data.Tip, NativeTray.TipLength);
        return data;
    }

    private IntPtr Hook(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message == NativeTray.CallbackMessage)
        {
            // Under version 4 the event is the low word of lParam; the high word is the icon id.
            var notification = (int)(lParam.ToInt64() & 0xFFFF);
            if (notification is NativeTray.NinSelect or NativeTray.NinKeySelect or NativeTray.WmContextMenu)
            {
                Invoked?.Invoke(this, EventArgs.Empty);
            }
            handled = true;
            return IntPtr.Zero;
        }
        if (taskbarCreated != 0 && message == (int)taskbarCreated)
        {
            Add();
        }
        return IntPtr.Zero;
    }
}
