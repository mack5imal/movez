using System.Globalization;
using System.IO;
using Movez.App.Desktop;
using Movez.App.Overlay;
using Movez.Core.Audio;
using Movez.Core.Library;
using Movez.Core.Routine;
using Movez.Core.Scheduler;
using Movez.Core.UI.Overlay;

namespace Movez.App.Debug;

/// <summary>
/// <c>Movez.exe --overlay-hygiene</c>: opens a real break overlay on every display over an app the
/// user is typing into, types at it, and checks that not one key got through. The port of Swift's
/// <c>OverlayHygiene</c>, with the assertions the Windows overlay's reject-if behaviours need.
/// </summary>
/// <remarks>
/// <para>
/// None of it can be unit tested (it is window state and keyboard input on a real desktop), so the
/// harness is the evidence instead. In order: a target window in a second process
/// (<see cref="HygieneTarget"/>, which the CI step starts) is put in front; the overlay is shown on every display; 20
/// keystrokes are sent with <c>SendInput</c>; then it asserts that an overlay window is on top at
/// the centre of every display, that the target received no key at all, and, once the overlay is
/// dismissed, that the keyboard hook is gone and the display is no longer held awake.
/// </para>
/// <para>
/// Whether the overlay became the foreground window is reported, not asserted: Windows may refuse a
/// background app the foreground, which is why the hook exists, so a refusal appends a known-defect
/// line instead of failing (DECISIONS 113). Every wait is bounded. Exit 0 when every assertion
/// held, 1 otherwise, 2 when the harness could not run at all.
/// </para>
/// </remarks>
internal static class OverlayHygiene
{
    public const int Keystrokes = 20;
    public static readonly TimeSpan PresentFor = TimeSpan.FromSeconds(3);

    /// <summary>The line a refused foreground adds, which the Known defects in <c>windows/TEST-CHECKLIST.md</c> carry when it shows.</summary>
    public const string KnownDefectLine = "known defect: the overlay did not become the foreground window; the keyboard hook held every key";

    public static int Run(string? outPath, string? targetLog, TextWriter output)
    {
        var report = new Hygiene.Report(output);
        var failures = new List<string>();
        try
        {
            return Run(report, failures, targetLog);
        }
        finally
        {
            foreach (var failure in failures)
            {
                report.Emit("FAIL " + failure);
            }
            report.Emit(failures.Count == 0 ? "overlay hygiene ok" : $"overlay hygiene FAILED ({failures.Count})");
            report.WriteTo(outPath);
        }
    }

    private static int Run(Hygiene.Report report, List<string> failures, string? targetLog)
    {
        var library = LibraryLoader.LoadBundled();
        var routine = new RoutineBuilder(library).Build(new RoutineContext { Seed = 2_026 });
        var monitors = Monitors.Current();
        report.Emit(string.Create(CultureInfo.InvariantCulture, $"screens={monitors.Count} ") + string.Join(" ", monitors.Select(Describe)));

        using var target = HygieneTargetWindow.Attach(targetLog, report.Emit);
        if (target is null)
        {
            failures.Add("the target window was not found");
            return 2;
        }
        var targetForeground = target.BringToFront();
        report.Emit($"targetForeground={Flag(targetForeground)}");
        if (!targetForeground)
        {
            failures.Add("the target window never became the foreground window, so there is nothing to protect");
            return 1;
        }

        using var controller = new OverlayWindowController { Log = report.Emit };
        var clock = new SystemClock();
        var viewModel = new OverlayViewModel(routine, clock.Now, clock, chimes: new RecordingChimePlayer(), skipsToday: 1);

        // How long the break takes to actually appear. A break that arrives a second late has
        // already interrupted whatever the user was doing, twice.
        var presentStart = DateTime.UtcNow;
        controller.Present(viewModel);
        _ = Hygiene.WaitUntil(() => controller.VisibleWindowCount >= monitors.Count, TimeSpan.FromSeconds(2));
        var presentMs = (DateTime.UtcNow - presentStart).TotalMilliseconds;
        _ = Hygiene.WaitUntil(() => controller.Foreground != OverlayForeground.Pending, TimeSpan.FromSeconds(3));
        Hygiene.Pump(TimeSpan.FromMilliseconds(500));

        var covered = monitors.Select(controller.CoversCentreOf).ToList();
        // Asking again for what is already held returns the flags in force, so this reads the state
        // without changing it.
        var stateDuring = NativeWindows.SetThreadExecutionState(NativeWindows.EsContinuous | NativeWindows.EsDisplayRequired);
        report.Emit(string.Create(CultureInfo.InvariantCulture,
            $"windows={controller.WindowCount} visible={controller.VisibleWindowCount} topmost={Flag(controller.AllTopmost)} coversEveryScreen={Flag(covered.All(c => c))} hook={Flag(controller.HasKeyboardHook)} displayAwake={Flag((stateDuring & NativeWindows.EsDisplayRequired) != 0)} presentMs={presentMs:F0}"));

        // The keystrokes go from a worker thread while this one pumps: the hook runs on this
        // thread, and Windows waits for it before delivering each key.
        var keysBefore = target.KeyCount;
        var typing = Task.Run(() =>
        {
            var sent = 0u;
            for (var index = 0; index < Keystrokes; index++)
            {
                sent += NativeWindows.Send(NativeWindows.KeyTap((ushort)('A' + index)));
                Thread.Sleep(20);
            }
            return sent;
        });
        _ = Hygiene.WaitUntil(() => typing.IsCompleted, TimeSpan.FromSeconds(10));
        Hygiene.Pump(TimeSpan.FromMilliseconds(500));
        var sentInputs = typing.IsCompletedSuccessfully ? typing.Result : 0;
        var received = target.KeyCount - keysBefore;
        var foreground = controller.Foreground == OverlayForeground.Activated;
        report.Emit(string.Create(CultureInfo.InvariantCulture,
            $"keystrokes={Keystrokes} inputsSent={sentInputs} swallowedByHook={controller.SwallowedKeys} targetStillForeground={Flag(target.IsForeground)}"));
        report.Emit(string.Create(CultureInfo.InvariantCulture, $"target received {received} keys"));
        report.Emit($"overlay became foreground: {(foreground ? "yes" : "no")}");
        if (!foreground)
        {
            report.Emit(KnownDefectLine);
        }

        if (sentInputs != Keystrokes * 2)
        {
            failures.Add(string.Create(CultureInfo.InvariantCulture, $"SendInput took {sentInputs} of {Keystrokes * 2} key events, so the test typed nothing"));
        }
        if (received != 0)
        {
            failures.Add(string.Create(CultureInfo.InvariantCulture, $"the target received {received} key messages: {string.Join(" | ", target.Keys.TakeLast(6))}"));
        }
        if (controller.WindowCount != monitors.Count)
        {
            failures.Add(string.Create(CultureInfo.InvariantCulture, $"{controller.WindowCount} overlay windows for {monitors.Count} displays"));
        }
        if (!controller.AllTopmost)
        {
            failures.Add("an overlay window is not topmost");
        }
        for (var index = 0; index < monitors.Count; index++)
        {
            if (!covered[index])
            {
                failures.Add(string.Create(CultureInfo.InvariantCulture, $"display {index} ({Describe(monitors[index])}) does not show an overlay window on top at its centre"));
            }
        }
        if ((stateDuring & NativeWindows.EsDisplayRequired) == 0)
        {
            failures.Add("the display was not held awake during the break");
        }

        // A break ended by sleep must come down at once, with nothing left behind.
        controller.Dismiss(animated: false);
        Hygiene.Pump(TimeSpan.FromMilliseconds(500));
        var stateAfter = NativeWindows.SetThreadExecutionState(NativeWindows.EsContinuous);
        var hookGone = !controller.HasKeyboardHook && !KeyboardBlocker.AnyInstalled;
        var displayReleased = (stateAfter & NativeWindows.EsDisplayRequired) == 0 && !controller.HoldsDisplayAwake;

        // With the hook gone, typing reaches the target again: the same harness would be wrong
        // if it could not tell a hook that blocks from a target that never hears anything.
        var keysAtDismiss = target.KeyCount;
        var backInFront = target.BringToFront();
        _ = NativeWindows.Send(NativeWindows.KeyTap((ushort)'Z'));
        Hygiene.Pump(TimeSpan.FromMilliseconds(500));
        report.Emit(string.Create(CultureInfo.InvariantCulture,
            $"windowsAfterDismiss={controller.WindowCount} hookRemoved={Flag(hookGone)} executionStateCleared={Flag(displayReleased)} targetBackInFront={Flag(backInFront)} keysAfterDismiss={target.KeyCount - keysAtDismiss}"));

        if (controller.WindowCount != 0)
        {
            failures.Add("overlay windows survived the dismissal");
        }
        if (!hookGone)
        {
            failures.Add("the keyboard hook is still installed after the break");
        }
        if (!displayReleased)
        {
            failures.Add("the display is still held awake after the break");
        }
        return failures.Count == 0 ? 0 : 1;
    }

    private static string Flag(bool value) => value ? "true" : "false";

    private static string Describe(Core.UI.MonitorLayout monitor) => string.Create(CultureInfo.InvariantCulture,
        $"[{monitor.Bounds.X},{monitor.Bounds.Y} {monitor.Bounds.Width}x{monitor.Bounds.Height} dpi={monitor.Dpi}{(monitor.IsPrimary ? " primary" : "")}]");
}
