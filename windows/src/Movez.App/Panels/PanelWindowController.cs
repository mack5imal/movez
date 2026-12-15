using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Movez.App.Desktop;
using Movez.Core.UI;
using Movez.Core.UI.DesignSystem;
using Movez.Core.UI.Panels;

namespace Movez.App.Panels;

/// <summary>
/// Puts the small panels on screen and, the whole point, never takes focus while doing it. The
/// port of Swift's <c>PanelWindowController</c>; the placement maths is the core's
/// <see cref="PanelPlacement"/>.
/// </summary>
/// <remarks>
/// A heads-up panel that stole the keyboard would put a stray character into whatever the user was
/// typing, which is the fastest way to get an app like this uninstalled. Everything here is in
/// service of that: a <see cref="NonActivatingWindow"/>, topmost, that is never activated, not even
/// by a click on its buttons. The heads-up and the micro-break sit top-centre of the working area
/// of the display the pointer is on, and the toast top-right, as on the Mac.
/// </remarks>
public sealed class PanelWindowController
{
    private readonly Dispatcher dispatcher = Dispatcher.CurrentDispatcher;
    private PanelSlot? panel;
    private PanelSlot? toast;
    private DispatcherTimer? timer;

    public PanelWindow? PanelWindow => panel?.Window;

    public PanelWindow? ToastWindow => toast?.Window;

    public PanelViewModel? PanelModel => panel?.Model;

    public PanelViewModel? ToastModel => toast?.Model;

    // Presenting

    /// <summary>The heads-up panel, or the micro-break in either of its moments.</summary>
    public void PresentPanel(PanelViewModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        HidePanel(animated: false);
        model.Actions.Dismiss = () => HidePanel();
        panel = Present(model, PanelHost.Build, PanelPlacement.PanelFrame);
        StartTicking();
    }

    public void PresentToast(PanelViewModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        HideToast(animated: false);
        model.Actions.Dismiss = () => HideToast();
        toast = Present(model, AwayToastView.Build, PanelPlacement.ToastFrame);
        StartTicking();
    }

    private static PanelSlot Present(PanelViewModel model, Func<PanelViewModel, FrameworkElement> build, Func<MovezSize, ScreenRect, double, ScreenRect> place)
    {
        var slot = new PanelSlot(model, build, place, Monitors.Active());
        slot.Layout();
        FadeIn(slot.Window);
        return slot;
    }

    // Ticking

    private void StartTicking()
    {
        if (timer is not null)
        {
            return;
        }
        timer = new DispatcherTimer(TimeSpan.FromSeconds(PanelPlacement.TickInterval), DispatcherPriority.Normal, (_, _) => Tick(), dispatcher);
        timer.Start();
    }

    private void Tick()
    {
        panel?.Model.Tick();
        toast?.Model.Tick();
        // Re-measured and re-placed every tick, because the body text (and so the height) changes
        // as the count-in becomes the movement, and a display may have come or gone.
        panel?.Layout();
        toast?.Layout();
        if (panel is null && toast is null)
        {
            StopTicking();
        }
    }

    private void StopTicking()
    {
        timer?.Stop();
        timer = null;
    }

    // Dismissing

    public void HidePanel(bool animated = true)
    {
        var slot = panel;
        panel = null;
        Close(slot, animated);
        if (toast is null)
        {
            StopTicking();
        }
    }

    public void HideToast(bool animated = true)
    {
        var slot = toast;
        toast = null;
        Close(slot, animated);
        if (panel is null)
        {
            StopTicking();
        }
    }

    private static void FadeIn(PanelWindow window)
    {
        window.Opacity = 0;
        window.Show();
        window.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(1, TimeSpan.FromSeconds(PanelPlacement.Fade)));
    }

    private static void Close(PanelSlot? slot, bool animated)
    {
        if (slot is null)
        {
            return;
        }
        slot.Detach();
        if (!animated)
        {
            slot.Window.Close();
            return;
        }
        var fade = new DoubleAnimation(0, TimeSpan.FromSeconds(PanelPlacement.Fade));
        fade.Completed += (_, _) => slot.Window.Close();
        slot.Window.BeginAnimation(UIElement.OpacityProperty, fade);
    }

    // Introspection, for the hygiene harness

    /// <summary>The panel's shell on screen in physical pixels: what <c>--panel-hygiene</c> reports.</summary>
    public ScreenRect? PanelShellFrame => panel?.ShellFrame;

    public ScreenRect? ToastShellFrame => toast?.ShellFrame;

    /// <summary>The display the panel was placed on.</summary>
    public MonitorLayout? PanelScreen => panel?.Screen;

    public MonitorLayout? ToastScreen => toast?.Screen;

    /// <summary>One shown panel: its model, its window and the display it is on.</summary>
    private sealed class PanelSlot
    {
        private readonly Func<PanelViewModel, FrameworkElement> build;
        private readonly Func<MovezSize, ScreenRect, double, ScreenRect> place;
        private readonly PanelHostView host = new();

        public PanelSlot(PanelViewModel model, Func<PanelViewModel, FrameworkElement> build, Func<MovezSize, ScreenRect, double, ScreenRect> place, MonitorLayout? screen)
        {
            Model = model;
            this.build = build;
            this.place = place;
            Screen = screen;
            host.Margin = new Thickness(PanelPlacement.ShadowMargin);
            Window = new PanelWindow { Content = host };
            Redraw();
            model.PropertyChanged += OnChanged;
        }

        public PanelViewModel Model { get; }

        public PanelWindow Window { get; }

        public MonitorLayout? Screen { get; private set; }

        public ScreenRect? ShellFrame { get; private set; }

        public void Detach() => Model.PropertyChanged -= OnChanged;

        private void OnChanged(object? sender, PropertyChangedEventArgs e) => Redraw();

        private void Redraw() => host.Show(() => host.Child = build(Model));

        /// <summary>
        /// Sizes the window to its content and puts its shell where the placement says on the
        /// working area, leaving it alone when it is already there. The display is the one the
        /// panel opened on while it is still attached, otherwise whichever the user is on: a panel
        /// pinned to a display that went away was placed where nobody can see it.
        /// </summary>
        public void Layout()
        {
            var monitors = Monitors.Current();
            if (Screen is not { } current || !monitors.Any(monitor => monitor.Bounds == current.Bounds))
            {
                Screen = Monitors.Active();
            }
            else
            {
                // Same display, but its scale or working area may have changed.
                Screen = monitors.First(monitor => monitor.Bounds == current.Bounds);
            }
            if (Screen is not { } screen || host.Child is not { } content)
            {
                return;
            }
            content.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            var shell = new MovezSize(content.DesiredSize.Width, content.DesiredSize.Height);
            if (shell.Width <= 0 || shell.Height <= 0)
            {
                return;
            }
            var shellFrame = place(shell, screen.WorkArea, screen.Scale);
            ShellFrame = shellFrame;
            var frame = PanelPlacement.WindowFrame(shellFrame, screen.Scale);
            if (Window.Frame != frame)
            {
                Window.Place(frame);
            }
        }
    }
}

/// <summary>
/// A panel's window: non-activating, topmost and transparent around the shell so its shadow is not
/// clipped. The Mac's <c>PanelWindow</c>.
/// </summary>
public sealed class PanelWindow : NonActivatingWindow
{
    public PanelWindow()
    {
        Title = "Movez";
    }
}

/// <summary>
/// Holds the live panel and redraws it whenever its view model changes, but never while one of its
/// buttons holds the mouse: a button that loses the mouse capture mid-click drops the click, where
/// SwiftUI keeps the button across a redraw. The panel counterpart of the overlay's
/// <c>FitsOverlayCardView.Show</c>.
/// </summary>
internal sealed class PanelHostView : Decorator
{
    private Action? pending;

    public PanelHostView()
    {
        HorizontalAlignment = HorizontalAlignment.Left;
        VerticalAlignment = VerticalAlignment.Top;
        LostMouseCapture += (_, _) =>
        {
            if (pending is not null)
            {
                _ = Dispatcher.BeginInvoke(Flush, DispatcherPriority.Input);
            }
        };
    }

    /// <summary>Runs <paramref name="redraw"/> now, or once the mouse capture ends.</summary>
    public void Show(Action redraw)
    {
        if (HoldsCapture)
        {
            pending = redraw;
            return;
        }
        pending = null;
        redraw();
    }

    private bool HoldsCapture =>
        Mouse.Captured is DependencyObject captured && (captured == this || (captured is Visual visual && IsAncestorOf(visual)));

    private void Flush()
    {
        if (pending is { } redraw && !HoldsCapture)
        {
            pending = null;
            redraw();
        }
    }
}
