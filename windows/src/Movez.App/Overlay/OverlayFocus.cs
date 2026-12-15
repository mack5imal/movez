using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using Movez.App.Desktop;

namespace Movez.App.Overlay;

/// <summary>What became of the overlay's request for the foreground.</summary>
public enum OverlayForeground
{
    /// <summary>Nothing has been asked yet, or the answer is not in.</summary>
    Pending,

    /// <summary>An overlay window was activated.</summary>
    Activated,

    /// <summary>Windows refused, twice; the keyboard hook alone keeps keys from leaking.</summary>
    Refused,
}

/// <summary>
/// Asks Windows to put an overlay window in front with the keyboard, the way that works most often
/// for a background app, and reports whether it did (DECISIONS 113).
/// </summary>
/// <remarks>
/// <para>
/// Windows grants <c>SetForegroundWindow</c> to a background process only in narrow cases, one of
/// which is that it sent the last input event, so the request starts with a dummy keystroke of an
/// unassigned key sent with <c>SendInput</c> (the trick Chromium and Signal use). Then
/// <c>SetForegroundWindow</c>, WPF's <c>Activate()</c> and <c>Keyboard.Focus</c>. Activation
/// completes asynchronously across threads, so the answer is read from the window's
/// <c>Activated</c> event, not from <c>GetForegroundWindow</c> straight after the call; without it
/// the whole sequence is tried once more, and the outcome is reported either way.
/// </para>
/// <para>
/// Attaching this thread's input to the foreground thread, the other well-known trick, is banned:
/// it ties the app's input queue to whatever app is in front and is known to hang both. The
/// keyboard hook is what makes a refusal harmless, so the overlay never needs it.
/// </para>
/// </remarks>
internal sealed class OverlayFocus
{
    /// <summary>An unassigned virtual-key code: pressing it does nothing in any app.</summary>
    public const ushort DummyKey = 0xE8;

    /// <summary>How long to wait for <c>Activated</c> before trying again or giving up.</summary>
    public static readonly TimeSpan Wait = TimeSpan.FromMilliseconds(400);

    private readonly Window window;
    private readonly Action<OverlayForeground, int> report;
    private DispatcherTimer? timer;
    private int attempts;
    private bool finished;

    private OverlayFocus(Window window, Action<OverlayForeground, int> report)
    {
        this.window = window;
        this.report = report;
    }

    /// <summary>
    /// Starts asking for <paramref name="window"/> to be activated. <paramref name="report"/> is
    /// called once, on the dispatcher, with the outcome and the number of attempts it took.
    /// </summary>
    public static OverlayFocus Request(Window window, Action<OverlayForeground, int> report)
    {
        var focus = new OverlayFocus(window, report);
        window.Activated += focus.OnActivated;
        focus.Attempt();
        return focus;
    }

    /// <summary>Stops listening; called when the window goes away before an answer came.</summary>
    public void Cancel()
    {
        finished = true;
        timer?.Stop();
        window.Activated -= OnActivated;
    }

    private void Attempt()
    {
        attempts += 1;
        _ = NativeWindows.Send(NativeWindows.KeyTap(DummyKey));
        if (window is PlacedWindow placed)
        {
            _ = NativeWindows.SetForegroundWindow(placed.Handle);
        }
        _ = window.Activate();
        _ = Keyboard.Focus(window);
        if (window.IsActive)
        {
            Finish(OverlayForeground.Activated);
            return;
        }
        timer?.Stop();
        timer = new DispatcherTimer(Wait, DispatcherPriority.Normal, (_, _) => OnTimeout(), window.Dispatcher);
        timer.Start();
    }

    private void OnTimeout()
    {
        timer?.Stop();
        if (finished)
        {
            return;
        }
        if (window.IsActive)
        {
            Finish(OverlayForeground.Activated);
        }
        else if (attempts < 2)
        {
            Attempt();
        }
        else
        {
            Finish(OverlayForeground.Refused);
        }
    }

    private void OnActivated(object? sender, EventArgs e) => Finish(OverlayForeground.Activated);

    private void Finish(OverlayForeground outcome)
    {
        if (finished)
        {
            return;
        }
        Cancel();
        report(outcome, attempts);
    }
}

/// <summary>
/// Holds the display awake while a break is on screen: the user is meant to step back from the
/// keyboard, so the idle display timer keeps counting through a break and would otherwise turn the
/// screen off a minute or two in. The port of the Mac's <c>idleDisplaySleepDisabled</c> activity.
/// </summary>
/// <remarks>
/// The execution state belongs to the calling thread, so both calls are made on the UI thread.
/// It does not stop a configured screen saver from starting, or the user from sleeping the PC.
/// </remarks>
internal static class DisplayAwake
{
    /// <summary>Asks for the display to stay on until <see cref="Release"/>.</summary>
    public static void Hold() => _ = NativeWindows.SetThreadExecutionState(NativeWindows.EsContinuous | NativeWindows.EsDisplayRequired);

    /// <summary>Lets the display sleep again, returning the flags that were set until now.</summary>
    public static uint Release() => NativeWindows.SetThreadExecutionState(NativeWindows.EsContinuous);
}
