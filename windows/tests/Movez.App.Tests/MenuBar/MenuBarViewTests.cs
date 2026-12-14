using System.Windows;
using System.Windows.Automation;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Movez.App.DesignSystem;
using Movez.App.MenuBar;
using Movez.Core.Debug.Fixtures;
using Movez.Core.UI.DesignSystem;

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
