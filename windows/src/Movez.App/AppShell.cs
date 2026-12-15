using System.ComponentModel;
using System.Windows;
using System.Windows.Threading;
using Movez.App.Audio;
using Movez.App.Desktop;
using Movez.App.DesignSystem;
using Movez.App.MenuBar;
using Movez.App.Notice;
using Movez.App.Overlay;
using Movez.App.Panels;
using Movez.App.Settings;
using Movez.App.Signals;
using Movez.Core.App;
using Movez.Core.Audio;
using Movez.Core.History;
using Movez.Core.Library;
using Movez.Core.Notice;
using Movez.Core.Scheduler;
using Movez.Core.Settings;
using Movez.Core.Signals;
using Movez.Core.UI.DesignSystem;
using Movez.Core.UI.MenuBar;
using Movez.Core.UI.Notice;
using Movez.Core.UI.Settings;

namespace Movez.App;

/// <summary>What a launch may change about the shell: the smoke run's clock and its quiet signals.</summary>
public sealed record AppShellOptions
{
    /// <summary>The clock the coordinator runs on; wall time unless the smoke run scales it.</summary>
    public Func<IClock>? Clock { get; init; }

    /// <summary>
    /// Whether the real signal readers and the power window are attached. The smoke run leaves them
    /// off: a CI runner nobody is typing at would read as away all day.
    /// </summary>
    public bool AttachSignals { get; init; } = true;

    /// <summary>The login-item service; the real <c>Run</c> value unless a test injects another.</summary>
    public ILaunchAtLoginService? LaunchAtLogin { get; init; }

    public IFatalPresenter? FatalPresenter { get; init; }

    /// <summary>Where the overlay's focus outcome and the shell's own lines go; nowhere by default.</summary>
    public Action<string>? Log { get; init; }
}

/// <summary>
/// The tray app itself: the port of Swift's <c>AppDelegate</c> and <c>MovezApp</c>. It loads what
/// the app cannot run without, asks for the health and safety notice when it has not been accepted,
/// then builds the coordinator over the data folder, the real signal readers and the WPF effect
/// sinks, and puts the icon in the notification area.
/// </summary>
/// <remarks>
/// The startup order is the Mac's: the libraries and the notice are loaded first and a failure is
/// fatal and loud; until the notice is accepted nothing is scheduled, polled or written, and the
/// tray's flyout can only bring the notice back or quit. The tray icon exists in both states, as
/// the Mac's menu-bar item does.
/// </remarks>
public sealed class AppShell : IDisposable
{
    private readonly LaunchArguments arguments;
    private readonly AppShellOptions options;
    private readonly Dispatcher dispatcher;
    private LaunchStores? stores;
    private SettingsStore? settings;
    private PowerWindow? powerWindow;
    private WindowsChimes? chimes;
    private OverlayWindowController? overlayController;
    private MenuBarState? shownTrayState;
    private bool disposed;

    public AppShell(LaunchArguments arguments, AppShellOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        this.arguments = arguments;
        this.options = options ?? new AppShellOptions();
        dispatcher = Dispatcher.CurrentDispatcher;
    }

    public AppCoordinator? Coordinator { get; private set; }

    public MenuBarViewModel? MenuBar { get; private set; }

    /// <summary>True while the health and safety notice is waiting to be accepted, so the flyout can say so.</summary>
    public bool AwaitingNotice { get; private set; }

    public NoticeWindowController NoticeWindow { get; } = new();

    public SettingsWindowController? SettingsWindow { get; private set; }

    public TrayIcon? Tray { get; private set; }

    public TrayFlyout? Flyout { get; private set; }

    public OverlayEffectSink? OverlaySink { get; private set; }

    public PanelEffectSink? PanelSink { get; private set; }

    /// <summary>The settings, once loaded.</summary>
    public SettingsStore? Settings => settings;

    /// <summary>Raised once the coordinator exists and has started.</summary>
    public event EventHandler? CoordinatorStarted;

    /// <summary>
    /// Loads the libraries and the notice, then starts the app, or first asks for the notice to be
    /// accepted. Returns false when something the app cannot run without would not load, after the
    /// fatal presenter has said so.
    /// </summary>
    public bool Launch()
    {
        var presenter = options.FatalPresenter ?? new MessageBoxFatalPresenter();
        if (Core.App.Launch.LoadLibrary(presenter) is not { } library
            || Core.App.Launch.LoadStrengthLibrary(library, presenter) is not { } strengthLibrary
            || Core.App.Launch.LoadNotice(presenter) is not { } notice)
        {
            return false;
        }
        stores = Core.App.Launch.OpenStores(dataDirOverride: arguments.DataDir);
        ISettingsBackend backend = stores.SettingsPath is { } path ? new JsonFileSettingsBackend(path) : new InMemorySettingsBackend();
        settings = new SettingsStore(backend);
        var loadedSettings = settings;

        if (!NoticeAcceptance.IsNeeded(loadedSettings.AcceptedNoticeVersion, notice))
        {
            StartCoordinator(library, strengthLibrary, notice, loadedSettings);
        }
        else
        {
            AwaitingNotice = true;
            NoticeWindow.Show(new NoticeViewModel(
                notice,
                NoticeViewModel.NoticeMode.Accept,
                loadedSettings,
                onAgree: () =>
                {
                    NoticeWindow.Close();
                    AwaitingNotice = false;
                    StartCoordinator(library, strengthLibrary, notice, loadedSettings);
                },
                onQuit: Quit));
        }
        MakeTray();
        return true;
    }

    /// <summary>The flyout's "Show notice", while it waits to be accepted.</summary>
    public void ShowPendingNotice() => NoticeWindow.BringForward();

    /// <summary>Opens the flyout against the tray icon: a click on the icon, or a second launch asking.</summary>
    public void OpenFlyout()
    {
        if (Flyout is not { } flyout)
        {
            return;
        }
        Tray?.TakeForeground();
        flyout.Open();
    }

    /// <summary>Quits the app: the Mac's <c>NSApp.terminate</c>. Disposal stops the coordinator.</summary>
    public void Quit()
    {
        if (disposed)
        {
            return;
        }
        if (Application.Current is { } application)
        {
            application.Shutdown(0);
        }
    }

    public void Dispose()
    {
        if (disposed)
        {
            return;
        }
        disposed = true;
        // The Mac stops the coordinator in applicationWillTerminate; the overlay goes too, so the
        // keyboard hook and the display request never outlive the app.
        Coordinator?.Stop();
        Flyout?.Close();
        Tray?.Dispose();
        powerWindow?.Dispose();
        overlayController?.Dispose();
        SettingsWindow?.Dispose();
        SettingsWindow?.ViewModel.Dispose();
        chimes?.Dispose();
    }

    /// <summary>Builds the coordinator from the embedded libraries and the user's saved state.</summary>
    private void StartCoordinator(MovementLibrary library, StrengthLibrary strengthLibrary, HealthNotice notice, SettingsStore loadedSettings)
    {
        var opened = stores ?? Core.App.Launch.OpenStores(dataDirOverride: arguments.DataDir);
        var clock = options.Clock?.Invoke() ?? new SystemClock();
        var coordinator = new AppCoordinator(
            library,
            loadedSettings,
            opened.History,
            clock,
            strengthLibrary: strengthLibrary,
            snapshotStore: opened.SnapshotStore)
        {
            StorageProblem = opened.Problem,
        };
        if (options.AttachSignals)
        {
            AttachSignals(coordinator);
        }
        AttachUI(coordinator, loadedSettings);
        coordinator.Start();
        Coordinator = coordinator;
        var menuBar = new MenuBarViewModel(coordinator, onQuit: Quit);
        menuBar.PropertyChanged += OnMenuBarChanged;
        MenuBar = menuBar;

        var settingsViewModel = new SettingsViewModel(
            loadedSettings,
            library,
            strengthLibrary,
            options.LaunchAtLogin ?? DefaultLaunchAtLogin(),
            openNotice: () => NoticeWindow.Show(new NoticeViewModel(
                notice,
                NoticeViewModel.NoticeMode.Read,
                loadedSettings,
                onClose: NoticeWindow.Close)),
            onChange: coordinator.SettingsChanged);
        SettingsWindow = new SettingsWindowController(
            settingsViewModel,
            () => new DebugViewModel(coordinator, action => dispatcher.BeginInvoke(action)));
        RefreshTray();
        CoordinatorStarted?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>The real readers, each a Windows question behind a core decision (DECISIONS 108–112), and the power window.</summary>
    private void AttachSignals(AppCoordinator coordinator)
    {
        coordinator.AttachSignals(
            WindowsSignals.Idle(),
            WindowsSignals.Microphone(),
            WindowsSignals.Capture(),
            WindowsSignals.Fullscreen());
        powerWindow = new PowerWindow(new PowerMonitor(() => coordinator.Clock.Now, () => coordinator.LastActivity, coordinator.PowerEvent));
    }

    /// <summary>Registers the surfaces that turn scheduler effects into windows and sound.</summary>
    private void AttachUI(AppCoordinator coordinator, SettingsStore loadedSettings)
    {
        chimes = new WindowsChimes();
        var gated = new GatedChimePlayer(chimes, () => loadedSettings.SoundsEnabled);
        overlayController = new OverlayWindowController { Log = options.Log };
        OverlaySink = new OverlayEffectSink(overlayController, gated);
        PanelSink = new PanelEffectSink(new PanelWindowController(), gated);
        coordinator.Register(new CompositeEffectSink([OverlaySink, PanelSink]));
    }

    private static ILaunchAtLoginService DefaultLaunchAtLogin() =>
        RegistryLaunchAtLogin.CurrentExecutable is { Length: > 0 } exe
            ? new RegistryLaunchAtLogin(exe)
            : new UnavailableLaunchAtLogin();

    // The tray

    private void MakeTray()
    {
        var state = TrayState();
        Tray = new TrayIcon(TrayPicture(state), Tooltip(state));
        shownTrayState = state;
        Tray.Invoked += (_, _) => OpenFlyout();
        Flyout = new TrayFlyout(FlyoutContent, () => Tray?.Rect());
    }

    /// <summary>What the flyout shows: the dropdown, the notice prompt, or a line while the coordinator is being made.</summary>
    private FrameworkElement FlyoutContent(Action close)
    {
        if (MenuBar is { } menuBar)
        {
            return MenuBarView.Build(menuBar.State, menuBar.Actions(close));
        }
        if (AwaitingNotice)
        {
            return NoticePendingMenu.Build(
                () =>
                {
                    close();
                    ShowPendingNotice();
                },
                Quit);
        }
        return MenuBarView.Shell(MenuBarView.Stretched(
            new MovezText("Movez is starting…", MovezType.MenuRow, Tokens.Text2), new Thickness(12)));
    }

    private void OnMenuBarChanged(object? sender, PropertyChangedEventArgs e)
    {
        RefreshTray();
        if (Flyout is { IsOpen: true } flyout)
        {
            flyout.Rebuild();
        }
    }

    /// <summary>Redraws the icon and its tooltip when what they show has changed.</summary>
    private void RefreshTray()
    {
        if (Tray is not { } tray)
        {
            return;
        }
        var state = TrayState();
        if (state == shownTrayState)
        {
            return;
        }
        shownTrayState = state;
        tray.Update(TrayPicture(state), Tooltip(state));
    }

    /// <summary>
    /// The dropdown's state, or, until the coordinator exists, the off-hours ring the Mac's
    /// menu-bar label shows while it waits.
    /// </summary>
    private MenuBarState TrayState() => MenuBar?.State ?? new MenuBarState { Mode = MenuBarMode.OffHours };

    private static System.Drawing.Icon TrayPicture(MenuBarState state)
    {
        // The small-icon size at the primary display's scale: 16 pixels at 100%, 24 at 150%.
        var primary = Monitors.Current().FirstOrDefault(monitor => monitor.IsPrimary);
        var wanted = 16 * (primary.Dpi > 0 ? primary.Scale : 1);
        var pixels = MenuBarIconImage.TraySizes.OrderBy(size => Math.Abs(size - wanted)).First();
        return MenuBarIconImage.TrayIcon(state, pixels, TaskbarThemes.Current());
    }

    /// <summary>"Movez · 32m": the countdown the Mac shows beside its icon, which a tray icon can only show on hover.</summary>
    private static string Tooltip(MenuBarState state) =>
        state.LabelText is { Length: > 0 } label ? "Movez · " + label : "Movez";
}

/// <summary>The real fatal presenter: a message box, then the app exits. The port of Swift's <c>AlertFatalPresenter</c>.</summary>
public sealed class MessageBoxFatalPresenter : IFatalPresenter
{
    public void PresentFatal(Exception failure)
    {
        ArgumentNullException.ThrowIfNull(failure);
        _ = MessageBox.Show(failure.Message, "Movez can't start", MessageBoxButton.OK, MessageBoxImage.Error);
    }
}
