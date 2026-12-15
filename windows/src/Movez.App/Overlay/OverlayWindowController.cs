using System.Windows;
using System.Windows.Input;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Microsoft.Win32;
using Movez.App.Desktop;
using Movez.Core.UI;
using Movez.Core.UI.Overlay;

namespace Movez.App.Overlay;

/// <summary>
/// Puts the break on screen and, just as importantly, takes it off again. The port of Swift's
/// <c>OverlayWindowController</c>.
/// </summary>
/// <remarks>
/// <para>
/// Every complaint this category of app collects is in here: an overlay that survives sleep, one
/// that lets keystrokes into the app underneath, one that never gives focus back, one that misses
/// the second display. Each has a counterpart below: one topmost window per display
/// (<see cref="OverlayPlacement"/>), the request for the foreground (<see cref="OverlayFocus"/>)
/// with the keyboard hook behind it (<see cref="KeyboardBlocker"/>), the display held awake for the
/// break, a rebuild whenever the displays change, and every one of them undone by
/// <see cref="Dismiss"/>, by <see cref="Dispose"/>, when the app exits and when it crashes.
/// </para>
/// <para>
/// The overlay's buttons work as on the Mac, through the view model; the way out of a break is
/// Skip from three seconds in, Snooze or Done (DECISIONS 87), and a window of it never closes by
/// itself, Alt+F4 included.
/// </para>
/// </remarks>
public sealed partial class OverlayWindowController : IDisposable
{
    /// <summary>
    /// How long the dim takes to fade once a break ends. A strength card fades faster
    /// (<see cref="StrengthOverlayScreen.CardFade"/>), so it is gone before the dim is.
    /// </summary>
    public const double DismissFade = 0.3;

    private readonly List<OverlayWindow> windows = [];
    private readonly Dispatcher dispatcher;
    private readonly KeyboardBlocker blocker;
    private readonly Func<IReadOnlyList<MonitorLayout>> monitors;
    private readonly Func<ScreenPoint> cursor;
    private object? session;
    private OverlayPlacement.Placement? placement;
    private OverlayFocus? focus;
    private DispatcherTimer? tickTimer;
    private IntPtr previousForeground;
    private bool watchingScreens;
    private bool disposed;

    /// <summary>
    /// Bumped on every presentation. A fade-out that completes after the next break has already
    /// opened would otherwise close the new break's windows and hand focus back to the app
    /// underneath, the exact keystroke leak this class exists to prevent.
    /// </summary>
    private int presentation;

    public OverlayWindowController()
        : this(Monitors.Current, Monitors.Cursor)
    {
    }

    /// <summary>A controller that reads the displays and the pointer from the given sources.</summary>
    internal OverlayWindowController(Func<IReadOnlyList<MonitorLayout>> monitors, Func<ScreenPoint> cursor)
    {
        this.monitors = monitors;
        this.cursor = cursor;
        dispatcher = Dispatcher.CurrentDispatcher;
        blocker = new KeyboardBlocker(IsOverlayForeground, dispatcher);
        blocker.KeyPressed += HandleKey;
        // The overlay closes if the app exits, however it exits: nothing of a break may outlive
        // the process that drew it.
        AppDomain.CurrentDomain.ProcessExit += OnProcessExit;
        AppDomain.CurrentDomain.UnhandledException += OnUnhandledException;
        dispatcher.ShutdownStarted += OnShutdownStarted;
    }

    /// <summary>Where the controller reports what the focus request came to; the hygiene harness reads it.</summary>
    public Action<string>? Log { get; set; }

    public bool IsPresenting => windows.Count > 0;

    public int WindowCount => windows.Count;

    public bool HasKeyboardHook => blocker.IsInstalled;

    public bool HoldsDisplayAwake { get; private set; }

    /// <summary>How many key events the hook has swallowed during this break.</summary>
    public int SwallowedKeys => blocker.Swallowed;

    /// <summary>What became of the latest request for the foreground.</summary>
    public OverlayForeground Foreground { get; private set; }

    public IReadOnlyList<Window> Windows => windows;

    /// <summary>The placement the windows were built from, for the hygiene harness.</summary>
    public OverlayPlacement.Placement? Placement => placement;

    // Presenting

    public void Present(OverlayViewModel viewModel) => PresentSession(viewModel);

    /// <summary>
    /// A strength or end-range break: the same windows, focus handling and keyboard capture, with
    /// the strength card in them.
    /// </summary>
    public void Present(StrengthOverlayViewModel viewModel) => PresentSession(viewModel);

    private void PresentSession(object viewModel)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        Dismiss(animated: false);
        presentation += 1;
        session = viewModel;
        previousForeground = NativeWindows.GetForegroundWindow();
        try
        {
            // The hook first, so not a key gets through while the windows are coming up.
            blocker.Install();
            Build();
            ObserveScreenChanges();
            StartTicking();
            KeepDisplayAwake();
        }
        catch
        {
            // A break half put up is taken down whole, hook and display request included.
            Dismiss(animated: false);
            throw;
        }
    }

    private void KeepDisplayAwake()
    {
        if (HoldsDisplayAwake)
        {
            return;
        }
        DisplayAwake.Hold();
        HoldsDisplayAwake = true;
    }

    private void LetDisplaySleep()
    {
        if (!HoldsDisplayAwake)
        {
            return;
        }
        _ = DisplayAwake.Release();
        HoldsDisplayAwake = false;
    }

    private void Build()
    {
        // Every display shows the whole break, all driven by the one view model, so a user who
        // looks at either screen can follow it and use its buttons. The display with the pointer
        // only decides which window is asked for the keyboard; the hook hears the keyboard whichever
        // it is.
        placement = OverlayPlacement.Place(monitors(), cursor());
        OverlayWindow? active = null;
        foreach (var frame in placement.Frames)
        {
            var window = new OverlayWindow(this, Content());
            window.Place(frame.Bounds);
            windows.Add(window);
            window.Show();
            if (placement.Active is { } chosen && chosen.MonitorIndex == frame.MonitorIndex)
            {
                active = window;
            }
        }
        if (active is null)
        {
            return;
        }
        Foreground = OverlayForeground.Pending;
        focus?.Cancel();
        focus = OverlayFocus.Request(active, (outcome, attempts) =>
        {
            Foreground = outcome;
            Log?.Invoke(outcome == OverlayForeground.Activated
                ? $"overlay became foreground: yes (attempts={attempts})"
                : $"overlay became foreground: no (attempts={attempts}); the keyboard hook is holding the keys");
        });
    }

    private System.Windows.Controls.Grid Content() => session switch
    {
        OverlayViewModel routine => new OverlayScreen(routine),
        StrengthOverlayViewModel timeline => new StrengthOverlayScreen(timeline),
        _ => new System.Windows.Controls.Grid(),
    };

    // Keyboard

    /// <summary>Whether the foreground window is one of the overlay's, in which case keys go to it.</summary>
    private bool IsOverlayForeground()
    {
        var foreground = NativeWindows.GetForegroundWindow();
        if (foreground == IntPtr.Zero)
        {
            return false;
        }
        foreach (var window in windows)
        {
            if (window.Handle == foreground)
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// What a key does during a break is <see cref="OverlayKeyMap"/>'s, whichever way it arrived.
    /// Escape deliberately does nothing: snoozing should be easier than skipping, and neither
    /// should happen by reflex.
    /// </summary>
    internal void HandleKey(int virtualKey)
    {
        switch (session)
        {
            case OverlayViewModel routine:
                switch (OverlayKeyMap.Routine(virtualKey))
                {
                    case OverlayKeyAction.Next:
                        routine.Next();
                        break;
                    case OverlayKeyAction.TogglePause:
                        routine.TogglePause();
                        break;
                    default:
                        break;
                }
                break;
            case StrengthOverlayViewModel timeline:
                _ = timeline.HandleKey(virtualKey);
                break;
            default:
                break;
        }
    }

    // Screens

    private void ObserveScreenChanges()
    {
        if (watchingScreens)
        {
            return;
        }
        SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
        watchingScreens = true;
    }

    private void StopObservingScreens()
    {
        if (!watchingScreens)
        {
            return;
        }
        SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
        watchingScreens = false;
    }

    private void OnDisplaySettingsChanged(object? sender, EventArgs e) => ScreensChanged();

    /// <summary>Called for <c>DisplaySettingsChanged</c> and for <c>WM_DISPLAYCHANGE</c> reaching any overlay window.</summary>
    internal void ScreensChanged() => _ = dispatcher.BeginInvoke(RebuildForScreenChange, DispatcherPriority.Normal);

    /// <summary>
    /// A display plugged in or unplugged mid-break gets its own copy of the break rather than a gap.
    /// Keyed on the session rather than on the windows: with every display gone there are no
    /// windows, and the break must come back when a display does. A break being dismissed has
    /// stopped watching the screens, as the Mac's does in <c>dismiss</c>, so a display change during
    /// the fade never rebuilds its windows.
    /// </summary>
    private void RebuildForScreenChange()
    {
        if (session is null || !watchingScreens)
        {
            return;
        }
        var now = monitors();
        if (placement is { } shown && windows.Count == shown.Frames.Count && OverlayPlacement.Fits(shown, now))
        {
            return;
        }
        CloseWindows();
        Build();
    }

    // Ticking

    private void StartTicking()
    {
        tickTimer?.Stop();
        tickTimer = new DispatcherTimer(TimeSpan.FromSeconds(1), DispatcherPriority.Normal, (_, _) => Tick(), dispatcher);
        tickTimer.Start();
    }

    private void Tick()
    {
        switch (session)
        {
            case OverlayViewModel routine:
                routine.Tick();
                break;
            case StrengthOverlayViewModel timeline:
                timeline.Tick();
                break;
            default:
                break;
        }
    }

    // Dismissing

    public void Dismiss(bool animated = true)
    {
        tickTimer?.Stop();
        tickTimer = null;
        LetDisplaySleep();
        blocker.Remove();
        StopObservingScreens();
        focus?.Cancel();
        focus = null;

        if (windows.Count == 0)
        {
            session = null;
            placement = null;
            return;
        }

        var generation = presentation;
        if (animated)
        {
            var fade = new DoubleAnimation(0, TimeSpan.FromSeconds(DismissFade));
            var remaining = windows.Count;
            foreach (var window in windows)
            {
                var animation = fade.Clone();
                animation.Completed += (_, _) =>
                {
                    remaining -= 1;
                    if (remaining == 0)
                    {
                        FinishDismiss(generation);
                    }
                };
                window.BeginAnimation(UIElement.OpacityProperty, animation);
            }
        }
        else
        {
            FinishDismiss(generation);
        }
    }

    private void FinishDismiss(int generation)
    {
        // A newer break took over while this one was fading; it owns the windows and the focus.
        if (generation != presentation)
        {
            return;
        }
        CloseWindows();
        session = null;
        placement = null;
        // Nothing of a finished break may ask for the foreground again.
        focus?.Cancel();
        focus = null;
        // Give focus back to whatever the user was in.
        if (previousForeground != IntPtr.Zero)
        {
            _ = NativeWindows.SetForegroundWindow(previousForeground);
        }
        previousForeground = IntPtr.Zero;
    }

    private void CloseWindows()
    {
        foreach (var window in windows)
        {
            window.CloseFromController();
        }
        windows.Clear();
    }

    // Exiting

    private void OnShutdownStarted(object? sender, EventArgs e) => Dispose();

    /// <summary>
    /// On another thread at process exit: only the hook can be removed from here. Windows clears a
    /// dead thread's execution state and destroys its windows with the process.
    /// </summary>
    private void OnProcessExit(object? sender, EventArgs e) => KeyboardBlocker.RemoveAll();

    private void OnUnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        KeyboardBlocker.RemoveAll();
        if (dispatcher.CheckAccess())
        {
            LetDisplaySleep();
        }
    }

    public void Dispose()
    {
        if (disposed)
        {
            return;
        }
        disposed = true;
        Dismiss(animated: false);
        blocker.Dispose();
        AppDomain.CurrentDomain.ProcessExit -= OnProcessExit;
        AppDomain.CurrentDomain.UnhandledException -= OnUnhandledException;
        dispatcher.ShutdownStarted -= OnShutdownStarted;
    }

    // Introspection, for the hygiene harness

    /// <summary>How many of the overlay's windows are on screen.</summary>
    public int VisibleWindowCount => windows.Count(window => window.IsVisible);

    /// <summary>Whether every window carries <c>WS_EX_TOPMOST</c>.</summary>
    public bool AllTopmost => windows.Count > 0 && windows.All(window => (NativeWindows.ExStyle(window.Handle) & NativeWindows.WsExTopmost) != 0);

    /// <summary>Whether the window on top at the centre of <paramref name="monitor"/> is one of the overlay's.</summary>
    public bool CoversCentreOf(MonitorLayout monitor)
    {
        var point = new NativeWindows.Point { X = (int)monitor.Bounds.MidX, Y = (int)monitor.Bounds.MidY };
        var hit = NativeWindows.WindowFromPoint(point);
        var root = hit == IntPtr.Zero ? IntPtr.Zero : NativeWindows.GetAncestor(hit, NativeWindows.GaRoot);
        return windows.Any(window => window.Handle == root || window.Handle == hit);
    }
}

/// <summary>
/// One display's overlay window: a borderless topmost tool window, pinned to its display in
/// physical pixels, that swallows every key it receives and never closes on its own.
/// </summary>
internal sealed class OverlayWindow : PlacedWindow
{
    private readonly OverlayWindowController controller;
    private bool closing;

    public OverlayWindow(OverlayWindowController controller, FrameworkElement content)
    {
        this.controller = controller;
        Title = "Movez break";
        Content = content;
        PreviewKeyDown += OnPreviewKeyDown;
        PreviewKeyUp += (_, e) => e.Handled = true;
        PreviewTextInput += (_, e) => e.Handled = true;
    }

    /// <summary>Closes the window, which nothing else may: Alt+F4 on a break is swallowed like any key.</summary>
    public void CloseFromController()
    {
        closing = true;
        Content = null;
        Close();
    }

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        base.OnClosing(e);
        if (!closing)
        {
            e.Cancel = true;
        }
    }

    protected override IntPtr? OnMessage(int message, IntPtr wParam, IntPtr lParam)
    {
        if (message == NativeWindows.WmDisplayChange)
        {
            controller.ScreensChanged();
        }
        return base.OnMessage(message, wParam, lParam);
    }

    /// <summary>
    /// Every key is swallowed, so a break never types into whatever was underneath it. A held key
    /// repeats; swallowed like every other key, but acted on once: holding Return used to walk
    /// through the whole break and record every block as done.
    /// </summary>
    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        e.Handled = true;
        if (e.IsRepeat)
        {
            return;
        }
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        controller.HandleKey(KeyInterop.VirtualKeyFromKey(key));
    }
}
