using System.ComponentModel;
using System.Windows;
using Movez.App.Desktop;
using Movez.Core.Modes;
using Movez.Core.UI.MenuBar;
using Movez.Core.UI.Settings;

namespace Movez.App.Settings;

/// <summary>
/// The settings window: one, kept and reused, in a standard Windows frame (title bar and close
/// button). The port of Swift's <c>SettingsWindowController</c>.
/// </summary>
/// <remarks>
/// It opens whenever the flyout asks for Settings, through <see cref="OpenSettingsRequests"/>, the
/// counterpart of the Mac's <c>.movezOpenSettings</c> notification; a request naming a mode opens
/// with that mode's setup already showing. Closing the window hides it and tells the view model,
/// which drops whatever sheet or draft was half done (UI-25) and stops the debug inspector (UI-24).
/// </remarks>
public sealed class SettingsWindowController : IDisposable
{
    private readonly Func<DebugViewModel>? makeDebug;
    private readonly Action<string?> onRequest;
    private DebugViewModel? debug;
    private Window? window;

    public SettingsWindowController(SettingsViewModel viewModel, Func<DebugViewModel>? debug = null)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        ViewModel = viewModel;
        makeDebug = debug;
        onRequest = setup =>
        {
            // The flyout names the mode whose setup it could not switch past; the window opens with
            // that setup's sheet already showing.
            if (setup is not null && BreakModeExtensions.From(setup) is { } mode)
            {
                ViewModel.Show(ModeSwitchAction.OpenSetup(mode));
            }
            Show();
        };
        OpenSettingsRequests.Requested += onRequest;
    }

    public SettingsViewModel ViewModel { get; }

    /// <summary>The window, once it has been opened.</summary>
    public Window? Window => window;

    public bool IsOpen => window?.IsVisible == true;

    public void Show()
    {
        if (debug is null && makeDebug is not null)
        {
            debug = makeDebug();
            ViewModel.Attach(debug);
        }
        ViewModel.SyncLaunchAtLogin();
        var target = window ?? MakeWindow();
        window = target;
        ViewModel.WindowOpened();
        if (!target.IsVisible)
        {
            CentreOnActiveDisplay(target);
            target.Show();
        }
        // A tray app is never in front by default, so the window would open behind whatever the
        // user was in.
        _ = target.Activate();
    }

    /// <summary>Hides the window, as its close button does.</summary>
    public void Close()
    {
        if (window is { IsVisible: true } open)
        {
            open.Hide();
            ViewModel.WindowClosed();
        }
    }

    public void Dispose()
    {
        OpenSettingsRequests.Requested -= onRequest;
        if (window is { } open)
        {
            open.Closing -= OnClosing;
            open.Close();
        }
        window = null;
    }

    private Window MakeWindow()
    {
        var made = new Window
        {
            Title = "Movez settings",
            Content = new SettingsScreen(ViewModel),
            SizeToContent = SizeToContent.WidthAndHeight,
            ResizeMode = ResizeMode.CanMinimize,
            WindowStyle = WindowStyle.SingleBorderWindow,
            WindowStartupLocation = WindowStartupLocation.Manual,
            ShowInTaskbar = true,
        };
        // Tab reaches every control, as on the Mac with keyboard navigation on (DECISIONS 121).
        DesignSystem.KeyboardAccess.SetNavigable(made, true);
        made.Closing += OnClosing;
        return made;
    }

    /// <summary>
    /// The close button hides a window that is kept rather than destroyed, so whatever sheet was
    /// open would otherwise greet the next open.
    /// </summary>
    private void OnClosing(object? sender, CancelEventArgs e)
    {
        e.Cancel = true;
        Close();
    }

    /// <summary>Centres the window on the display the pointer is on, as <c>NSWindow.center()</c> centres on the active screen.</summary>
    internal static void CentreOnActiveDisplay(Window target)
    {
        if (Monitors.Active() is not { } monitor)
        {
            target.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            return;
        }
        var scale = monitor.Scale;
        var width = double.IsNaN(target.Width) ? 0 : target.Width;
        var height = double.IsNaN(target.Height) ? 0 : target.Height;
        if (target.Content is FrameworkElement content)
        {
            content.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            width = Math.Max(width, content.DesiredSize.Width);
            height = Math.Max(height, content.DesiredSize.Height);
        }
        var work = monitor.WorkArea;
        target.Left = (work.MidX / scale) - (width / 2);
        target.Top = Math.Max(work.MinY / scale, (work.MidY / scale) - (height / 2));
    }
}
