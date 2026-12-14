using System.Windows;
using System.Windows.Automation;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Movez.App.DesignSystem;
using Movez.App.MenuBar;
using Movez.Core.Debug.Fixtures;
using Movez.Core.UI.DesignSystem;
using Movez.Core.UI.MenuBar;

namespace Movez.App.Tests.MenuBar;

/// <summary>
/// The tray flyout offers the rows its state lists, and the tray icon comes in every size and ink
/// the taskbar needs. Which rows a state offers is the core's <c>MenuBarState.Rows</c>, tested in
/// MenuBarRowsTests; these only check the view and the icon, so no Swift test maps here.
/// </summary>
public sealed class MenuBarViewTests
{
    [Fact]
    public void testTheSittingMenuOffersItsRowsInOrder() => Wpf.Run(() =>
    {
        var view = MenuBarView.Build(SnapshotFixtures.MenuSitting());
        Assert.Equal(new List<string> { "Take a break now", "Pause for", "Settings…", "Quit Movez" }, RowNames(view));
        Assert.Equal(Tokens.Metric.MenuWidth, view.Width);
    });

    [Fact]
    public void testAPausedMenuOffersResumeFirst() => Wpf.Run(() =>
    {
        var names = RowNames(MenuBarView.Build(SnapshotFixtures.MenuPaused()));
        Assert.Equal("Resume now", names[0]);
    });

    [Fact]
    public void testThePendingNoticeMenuOffersOnlyTheNoticeAndQuit() => Wpf.Run(() =>
    {
        Assert.Equal(new List<string> { "Show notice", "Quit Movez" }, RowNames(NoticePendingMenu.Build()));
    });

    [Fact]
    public void testTheTrayIconComesAtEveryScalingSize() => Wpf.Run(() =>
    {
        var icons = MenuBarIconImage.TrayIcons(SnapshotFixtures.MenuSitting(), TaskbarTheme.Dark);
        Assert.Equal(MenuBarIconImage.TraySizes, icons.Keys.Order());
        Assert.Equal(new List<int> { 16, 20, 24, 32 }, MenuBarIconImage.TraySizes);
        foreach (var (pixels, icon) in icons)
        {
            Assert.Equal(pixels, icon.Width);
            Assert.Equal(pixels, icon.Height);
            icon.Dispose();
        }
    });

    [Fact]
    public void testTheGlyphIsWhiteOnADarkTaskbarAndDarkOnALightOne() => Wpf.Run(() =>
    {
        var state = SnapshotFixtures.MenuSitting();
        Assert.True(Brightest(MenuBarIconImage.Image(state, 32, MenuBarIconImage.Ink(TaskbarTheme.Dark))) > 200);
        Assert.True(Brightest(MenuBarIconImage.Image(state, 32, MenuBarIconImage.Ink(TaskbarTheme.Light))) < 60);
    });

    [Fact]
    public void testOnlyALightThemeValueMakesTheTaskbarLight()
    {
        Assert.Equal(TaskbarTheme.Light, TaskbarThemes.FromValue(1));
        Assert.Equal(TaskbarTheme.Dark, TaskbarThemes.FromValue(0));
        Assert.Equal(TaskbarTheme.Dark, TaskbarThemes.FromValue(null));
    }

    [Fact]
    public void testAMinuteStepTurnsTheAccentWhilePressed() => Wpf.Run(() =>
    {
        var view = MenuBarView.Build(SnapshotFixtures.MenuSitting());
        var window = Host(view);
        try
        {
            var step = Descendants(view).OfType<PressableCapsule>()
                .Single(capsule => AutomationProperties.GetName(capsule) == "5 min");
            Assert.Equal(Tokens.Text3, LabelColor(step));

            Press(step, UIElement.MouseLeftButtonDownEvent);
            Assert.True(step.IsPressed);
            Assert.Equal(Tokens.Accent, LabelColor(step));

            Press(step, UIElement.MouseLeftButtonUpEvent);
            Assert.False(step.IsPressed);
            Assert.Equal(Tokens.Text3, LabelColor(step));
        }
        finally
        {
            window.Close();
        }
    });

    [Fact]
    public void testAPausePillFillsWithTheAccentWhilePressedAndRevertsWhenCaptureIsLost() => Wpf.Run(() =>
    {
        var row = PillRow.Make(PauseOptionExtensions.AllCases, _ => { });
        var window = Host(row);
        try
        {
            var pill = Descendants(row).OfType<PressableCapsule>().First();
            Assert.Equal(TokenBrushes.Brush(Tokens.AccentTintSegmented), pill.Background);
            Assert.Equal(Tokens.Text2, LabelColor(pill));

            Press(pill, UIElement.MouseLeftButtonDownEvent);
            Assert.Equal(TokenBrushes.Brush(Tokens.Accent), pill.Background);
            Assert.Equal(Tokens.Ink, LabelColor(pill));

            // Capture taken away mid-press (another window, a modal) ends the press as a release does.
            Assert.True(pill.IsMouseCaptured, "a press captures the mouse");
            Mouse.Capture(null);
            Assert.False(pill.IsPressed);
            Assert.Equal(TokenBrushes.Brush(Tokens.AccentTintSegmented), pill.Background);
            Assert.Equal(Tokens.Text2, LabelColor(pill));
        }
        finally
        {
            window.Close();
        }
    });

    /// <summary>Shows the view in a real window, since a press captures the mouse and only a shown element can.</summary>
    private static Window Host(FrameworkElement content)
    {
        var window = new Window
        {
            WindowStyle = WindowStyle.None,
            ResizeMode = ResizeMode.NoResize,
            SizeToContent = SizeToContent.WidthAndHeight,
            Left = 0,
            Top = 0,
            Content = content,
        };
        window.Show();
        window.Activate();
        window.UpdateLayout();
        return window;
    }

    private static void Press(UIElement element, RoutedEvent routedEvent) =>
        element.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left)
        {
            RoutedEvent = routedEvent,
            Source = element,
        });

    private static MovezColor LabelColor(PressableCapsule capsule) => Assert.IsType<MovezText>(capsule.Child).Spans[0].Color;

    /// <summary>The brightest channel of any pixel the icon actually paints.</summary>
    private static int Brightest(BitmapSource image)
    {
        var straight = new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0);
        var pixels = new byte[straight.PixelWidth * straight.PixelHeight * 4];
        straight.CopyPixels(pixels, straight.PixelWidth * 4, 0);
        var brightest = -1;
        for (var i = 0; i < pixels.Length; i += 4)
        {
            if (pixels[i + 3] > 128)
            {
                brightest = Math.Max(brightest, Math.Max(pixels[i], Math.Max(pixels[i + 1], pixels[i + 2])));
            }
        }
        return brightest;
    }

    private static List<string> RowNames(DependencyObject root) =>
        Descendants(root).OfType<MenuRow>().Select(row => AutomationProperties.GetName(row)).ToList();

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
}
