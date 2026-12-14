using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Movez.App.DesignSystem;
using Movez.App.Overlay;
using Movez.Core.Library;
using Movez.Core.Modes;
using Movez.Core.Routine;
using Movez.Core.Scheduler;
using Movez.Core.UI.Overlay;

namespace Movez.App.Tests.Overlay;

using Routine = Movez.Core.Routine.Routine;

/// <summary>
/// The live overlay screens in a real window. They redraw their card on every tick, and a click
/// held across a tick must still land, as it does on the Mac, where SwiftUI keeps the button's
/// identity through a redraw. Windows-only mechanics, so no Swift test maps here.
/// </summary>
public sealed class OverlayScreenTests
{
    [Fact]
    public void testATickDuringAPressDoesNotDropTheClick() => Wpf.Run(() =>
    {
        var clock = new ManualClock(new DateTimeOffset(2026, 9, 7, 9, 0, 0, TimeSpan.Zero));
        var library = LibraryLoader.LoadBundled();
        var blocks = new List<string> { "CIR-02", "FLX-01", "STR-04", "BRE-01" }
            .Select(id => library.Movement(id))
            .OfType<Movement>()
            .Select(movement => new RoutineBlock(movement, 60));
        var viewModel = new OverlayViewModel(
            new Routine(Guid.NewGuid(), new ValueList<RoutineBlock>(blocks)), clock.Now, clock, mode: BreakMode.Movement);
        var screen = new OverlayScreen(viewModel);
        var window = new Window
        {
            WindowStyle = WindowStyle.None,
            Topmost = true,
            ResizeMode = ResizeMode.NoResize,
            Left = 0,
            Top = 0,
            Width = 1200,
            Height = 900,
            Content = screen,
        };
        try
        {
            window.Show();
            window.Activate();
            Pump();
            var pause = Descendants(screen).OfType<MovezButton>()
                .Single(button => AutomationPropertiesName(button) == "Pause");
            var centre = pause.PointToScreen(new Point(pause.ActualWidth / 2, pause.ActualHeight / 2));
            // The button checks the click ends over it, and WPF only knows where the mouse is once
            // it has seen a real move, so the cursor is moved there and the move waited for.
            Assert.True(SetCursorPos((int)centre.X + 1, (int)centre.Y) != 0, "the cursor moves");
            Assert.True(SetCursorPos((int)centre.X, (int)centre.Y) != 0, "the cursor moves over Pause");
            var deadline = DateTime.UtcNow.AddSeconds(5);
            while (!pause.IsMouseOver && DateTime.UtcNow < deadline)
            {
                Pump();
                Thread.Sleep(20);
            }
            Assert.True(pause.IsMouseOver, "WPF sees the mouse over Pause");

            Press(pause, UIElement.MouseLeftButtonDownEvent);
            Assert.Same(pause, Mouse.Captured);

            clock.Advance(1);
            viewModel.Tick();
            Pump();
            Assert.True(screen.IsAncestorOf(pause), "the card is not swapped out from under a pressed button");

            Press(pause, UIElement.MouseLeftButtonUpEvent);
            Pump();

            Assert.True(viewModel.State.IsPaused, "the click held across the tick still pauses the break");
            Assert.False(screen.IsAncestorOf(pause), "the redraw the tick asked for runs once the click is over");
        }
        finally
        {
            window.Close();
        }
    });

    private static void Press(UIElement element, RoutedEvent routedEvent) =>
        element.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left)
        {
            RoutedEvent = routedEvent,
            Source = element,
        });

    /// <summary>Runs everything queued on the dispatcher, layout and render included.</summary>
    private static void Pump() =>
        Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);

    private static string AutomationPropertiesName(DependencyObject element) =>
        System.Windows.Automation.AutomationProperties.GetName(element);

    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
        {
            var child = VisualTreeHelper.GetChild(root, index);
            yield return child;
            foreach (var descendant in Descendants(child))
            {
                yield return descendant;
            }
        }
    }

    [DllImport("user32.dll")]
    private static extern int SetCursorPos(int x, int y);
}
