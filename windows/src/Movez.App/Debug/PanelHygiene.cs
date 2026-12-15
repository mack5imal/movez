using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Media;
using Movez.App.Desktop;
using Movez.App.DesignSystem;
using Movez.App.Overlay;
using Movez.App.Panels;
using Movez.Core.Audio;
using Movez.Core.Debug.Fixtures;
using Movez.Core.Library;
using Movez.Core.Routine;
using Movez.Core.Scheduler;
using Movez.Core.UI;
using Movez.Core.UI.Overlay;
using Movez.Core.UI.Panels;

namespace Movez.App.Debug;

/// <summary>
/// <c>Movez.exe --panel-hygiene</c>: shows each floating panel over an app the user is typing into
/// and checks that putting it on screen, and clicking its button, took nothing away from that app.
/// The port of Swift's <c>PanelHygiene</c>.
/// </summary>
/// <remarks>
/// For the heads-up (plain, deferred, strength), the micro-break (count-in, running, strength), the
/// toast, and a toast over a break overlay: the foreground window is read before and after the panel
/// appears and must not change; the panel must still be non-activating; its shell must sit where
/// the Mac puts it (top-centre, or top-right for the toast, <see cref="PanelPlacement.TopInset"/>
/// below the top of the working area); and a real click on its first button must reach the button
/// without activating the panel or moving the foreground. None of it can be unit tested, so the
/// harness is the evidence. Exit 0 when every check held, 1 otherwise, 2 when it could not run.
/// </remarks>
internal static class PanelHygiene
{
    public static readonly TimeSpan PresentFor = TimeSpan.FromSeconds(1);

    /// <summary>Placement is rounded to whole pixels, so a pixel of slack is the tolerance.</summary>
    public const double Tolerance = 1;

    public static int Run(string? outPath, string? targetLog, TextWriter output)
    {
        var report = new Hygiene.Report(output);
        var failures = new List<string>();
        var code = 2;
        try
        {
            code = Run(report, failures, targetLog);
            return code;
        }
        finally
        {
            foreach (var failure in failures)
            {
                report.Emit("FAIL " + failure);
            }
            report.Emit(failures.Count == 0 && code == 0 ? "panel hygiene ok" : $"panel hygiene FAILED ({failures.Count})");
            report.WriteTo(outPath);
        }
    }

    private static int Run(Hygiene.Report report, List<string> failures, string? targetLog)
    {
        using var target = HygieneTargetWindow.Attach(targetLog, report.Emit);
        if (target is null)
        {
            failures.Add("the target window was not found");
            return 2;
        }
        if (!target.BringToFront())
        {
            failures.Add("the target window never became the foreground window, so there is nothing to protect");
            return 1;
        }
        report.Emit("targetForeground=true");

        var controller = new PanelWindowController();
        foreach (var (name, model) in PanelFixtures())
        {
            failures.AddRange(Show(name, model, toast: false, controller, report));
        }
        failures.AddRange(Show("toast", SnapshotFixtures.AwayToast(), toast: true, controller, report));

        // A toast while a break is on screen must not take the foreground from the break either,
        // or the break's keys would follow it.
        using var overlay = new OverlayWindowController();
        var library = LibraryLoader.LoadBundled();
        var routine = new RoutineBuilder(library).Build(new RoutineContext { Seed = 2_026 });
        var clock = new SystemClock();
        overlay.Present(new OverlayViewModel(routine, clock.Now, clock, chimes: new RecordingChimePlayer(), skipsToday: 1));
        _ = Hygiene.WaitUntil(() => overlay.Foreground != OverlayForeground.Pending, TimeSpan.FromSeconds(3));
        Hygiene.Pump(TimeSpan.FromMilliseconds(300));
        var overlayForeground = overlay.Foreground == OverlayForeground.Activated ? "yes" : "no";
        report.Emit("overlay shown, overlayForeground=" + overlayForeground);
        failures.AddRange(Show("toast-over-overlay", SnapshotFixtures.AwayToast(), toast: true, controller, report));
        overlay.Dismiss(animated: false);
        Hygiene.Pump(TimeSpan.FromMilliseconds(200));
        return failures.Count == 0 ? 0 : 1;
    }

    private static List<(string Name, PanelViewModel Model)> PanelFixtures() =>
    [
        ("headsup", SnapshotFixtures.HeadsUp()),
        ("headsup-deferred", SnapshotFixtures.HeadsUp(deferred: true)),
        ("micro-countin", SnapshotFixtures.MicroCountIn()),
        ("micro-running", SnapshotFixtures.MicroRunning()),
        ("headsup-strength", SnapshotFixtures.StrengthHeadsUp()),
        ("micro-strength-running", SnapshotFixtures.StrengthMicroRunning()),
    ];

    private static List<string> Show(string name, PanelViewModel model, bool toast, PanelWindowController controller, Hygiene.Report report)
    {
        var failures = new List<string>();
        var before = NativeWindows.GetForegroundWindow();
        if (toast)
        {
            controller.PresentToast(model);
        }
        else
        {
            controller.PresentPanel(model);
        }
        // Counted after presenting, since presenting installs the controller's own dismiss.
        var clicks = 0;
        var actions = model.Actions;
        actions.StartNow = () => clicks += 1;
        actions.Snooze = () => clicks += 1;
        actions.Skip = () => clicks += 1;
        actions.MicroStartNow = () => clicks += 1;
        actions.MicroSnooze = () => clicks += 1;
        actions.MicroSkip = () => clicks += 1;
        actions.ReverseToast = () => clicks += 1;
        Hygiene.Pump(PresentFor);

        var window = toast ? controller.ToastWindow : controller.PanelWindow;
        var screen = toast ? controller.ToastScreen : controller.PanelScreen;
        var after = NativeWindows.GetForegroundWindow();
        var nonactivating = window?.IsNonActivating ?? false;
        var shell = ActualShell(window, screen);
        var work = screen?.WorkArea ?? default;
        var scale = screen?.Scale ?? 1;
        var line = string.Create(CultureInfo.InvariantCulture,
            $"panel={name} frame={Rect(shell)} work={Rect(work)} dpi={screen?.Dpi ?? 0} foregroundBefore={Hex(before)} foregroundAfter={Hex(after)} nonactivating={Flag(nonactivating)}");
        double centreDelta = 0;
        double topDelta;
        double rightDelta = 0;
        topDelta = Math.Abs(shell.MinY - (work.MinY + (PanelPlacement.TopInset * scale)));
        if (toast)
        {
            rightDelta = Math.Abs(work.MaxX - shell.MaxX - (PanelPlacement.ToastInset * scale));
            line += string.Create(CultureInfo.InvariantCulture, $" rightDelta={rightDelta:0.##} topDelta={topDelta:0.##}");
        }
        else
        {
            centreDelta = Math.Abs(shell.MidX - work.MidX);
            line += string.Create(CultureInfo.InvariantCulture, $" centreDelta={centreDelta:0.##} topDelta={topDelta:0.##}");
        }

        if (window is null || screen is null)
        {
            failures.Add($"{name}: no window was shown");
        }
        if (after != before)
        {
            failures.Add($"{name}: the foreground moved from {Hex(before)} to {Hex(after)}");
        }
        if (!nonactivating)
        {
            failures.Add($"{name}: the panel was activated or lost WS_EX_NOACTIVATE");
        }
        if (centreDelta > Tolerance)
        {
            failures.Add(string.Create(CultureInfo.InvariantCulture, $"{name}: off centre by {centreDelta} px"));
        }
        if (topDelta > Tolerance)
        {
            failures.Add(string.Create(CultureInfo.InvariantCulture, $"{name}: top off by {topDelta} px"));
        }
        if (rightDelta > Tolerance)
        {
            failures.Add(string.Create(CultureInfo.InvariantCulture, $"{name}: right inset off by {rightDelta} px"));
        }

        // A real click on the panel's first button: it must arrive, and must not activate anything.
        // One more press is allowed when the first is lost: about one CI run in two lost a single
        // click on a different panel each time while every other arrived, and the panels redraw
        // each second, so a press can land as the button under it is replaced. The count is
        // reported, so a panel that only ever answers the second press still shows in the log
        // (DECISIONS 122).
        var clickBefore = NativeWindows.GetForegroundWindow();
        var clicked = false;
        var attempts = 0;
        while (window is not null && clicks == 0 && attempts < 2)
        {
            attempts += 1;
            clicked = Click(window);
            Hygiene.Pump(TimeSpan.FromMilliseconds(400));
            if (!clicked)
            {
                break;
            }
        }
        var clickAfter = NativeWindows.GetForegroundWindow();
        var activatedByClick = window?.IsActive ?? false;
        line += string.Create(CultureInfo.InvariantCulture,
            $" clickSent={Flag(clicked)} clickAttempts={attempts} clickReachedButton={Flag(clicks > 0)} foregroundAfterClick={Hex(clickAfter)} activatedByClick={Flag(activatedByClick)}");
        report.Emit(line);
        if (!clicked)
        {
            failures.Add($"{name}: no button to click was found");
        }
        else if (clicks == 0)
        {
            failures.Add($"{name}: the click never reached the button");
        }
        if (clickAfter != clickBefore)
        {
            failures.Add($"{name}: clicking the panel moved the foreground from {Hex(clickBefore)} to {Hex(clickAfter)}");
        }
        if (activatedByClick)
        {
            failures.Add($"{name}: clicking the panel activated it");
        }

        if (toast)
        {
            controller.HideToast(animated: false);
        }
        else
        {
            controller.HidePanel(animated: false);
        }
        Hygiene.Pump(TimeSpan.FromMilliseconds(200));
        return failures;
    }

    /// <summary>The shell where Windows actually put it: the window's rectangle less the shadow margin.</summary>
    private static ScreenRect ActualShell(PanelWindow? window, MonitorLayout? screen)
    {
        if (window is null || window.Handle == IntPtr.Zero || !NativeWindows.GetWindowRect(window.Handle, out var rect))
        {
            return default;
        }
        return PanelPlacement.ShellFrame(Monitors.ToScreenRect(rect), screen?.Scale ?? 1);
    }

    /// <summary>Moves the pointer to the centre of the panel's first enabled button and clicks there with <c>SendInput</c>.</summary>
    private static bool Click(PanelWindow window)
    {
        if (FirstButton(window) is not { } button)
        {
            return false;
        }
        var centre = button.PointToScreen(new Point(button.ActualWidth / 2, button.ActualHeight / 2));
        var x = (int)Math.Round(centre.X);
        var y = (int)Math.Round(centre.Y);
        // Moved onto the button in two steps, as a hand would, so WPF has seen the pointer over
        // the button before the press: the first panel of a run missed a click that arrived with
        // no move before it.
        _ = NativeWindows.SetCursorPos(x - 2, y - 2);
        Hygiene.Pump(TimeSpan.FromMilliseconds(100));
        _ = NativeWindows.SetCursorPos(x, y);
        Hygiene.Pump(TimeSpan.FromMilliseconds(200));
        return NativeWindows.Send(NativeWindows.LeftClick()) == 2;
    }

    private static PressableCapsule? FirstButton(DependencyObject root)
    {
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
        {
            var child = VisualTreeHelper.GetChild(root, index);
            if (child is PressableCapsule { IsEnabled: true, IsVisible: true, Action: not null } capsule && capsule.ActualWidth > 0)
            {
                return capsule;
            }
            if (FirstButton(child) is { } found)
            {
                return found;
            }
        }
        return null;
    }

    private static string Rect(ScreenRect rect) => string.Create(CultureInfo.InvariantCulture, $"{rect.X:0.##},{rect.Y:0.##},{rect.Width:0.##},{rect.Height:0.##}");

    private static string Hex(IntPtr handle) => "0x" + handle.ToInt64().ToString("X", CultureInfo.InvariantCulture);

    private static string Flag(bool value) => value ? "true" : "false";
}
