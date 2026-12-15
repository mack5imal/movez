using System.ComponentModel;
using System.Windows;
using Movez.App.Desktop;
using Movez.App.Settings;
using Movez.Core.UI.Notice;

namespace Movez.App.Notice;

/// <summary>
/// The window the notice is read and accepted in. The port of Swift's <c>NoticeWindowController</c>.
/// </summary>
/// <remarks>
/// One window, reused, in a standard Windows frame. At launch it is the only thing Movez shows, and
/// closing it means Quit: nothing runs until the notice is accepted. From Settings, closing it just
/// closes it.
/// </remarks>
public sealed class NoticeWindowController
{
    private Window? window;

    /// <summary>What the window shows now, or null before it was first shown.</summary>
    public NoticeViewModel? ViewModel { get; private set; }

    public Window? Window => window;

    public bool IsOpen => window?.IsVisible == true;

    public void Show(NoticeViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        ViewModel = viewModel;
        var target = window ?? MakeWindow();
        window = target;
        var visible = Monitors.Active() is { } monitor ? monitor.WorkArea.Height / monitor.Scale : (double?)null;
        target.Content = new NoticeScreen(viewModel, NoticeScreen.HeightFitting(visible));
        if (!target.IsVisible)
        {
            SettingsWindowController.CentreOnActiveDisplay(target);
            target.Show();
        }
        // A tray app is never in front by default, so the window would open behind whatever the
        // user was in.
        _ = target.Activate();
    }

    /// <summary>Brings an open window back to the front, from the flyout's "Show notice".</summary>
    public void BringForward()
    {
        if (window is { IsVisible: true } open)
        {
            _ = open.Activate();
        }
    }

    public void Close() => window?.Hide();

    private Window MakeWindow()
    {
        var made = new Window
        {
            Title = "Health, safety and terms",
            SizeToContent = SizeToContent.WidthAndHeight,
            ResizeMode = ResizeMode.NoResize,
            WindowStyle = WindowStyle.SingleBorderWindow,
            WindowStartupLocation = WindowStartupLocation.Manual,
            ShowInTaskbar = true,
        };
        // Tab reaches every control, as on the Mac with keyboard navigation on (DECISIONS 121).
        DesignSystem.KeyboardAccess.SetNavigable(made, true);
        made.Closing += OnClosing;
        return made;
    }

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        e.Cancel = true;
        if (ViewModel?.Mode == NoticeViewModel.NoticeMode.Accept)
        {
            ViewModel.Quit();
            return;
        }
        window?.Hide();
    }
}
