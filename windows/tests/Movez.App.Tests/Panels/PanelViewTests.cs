using System.Windows;
using System.Windows.Automation;
using System.Windows.Media;
using Movez.App.DesignSystem;
using Movez.App.Panels;
using Movez.Core.Debug.Fixtures;
using Movez.Core.UI.DesignSystem;

namespace Movez.App.Tests.Panels;

/// <summary>
/// The panel views offer what their Swift twins offer, drawn from the same fixtures the snapshots
/// use. The behaviour behind each button is the core view model's, tested in MicroPanelTests and
/// PanelViewModelTests; these only check the views wire it up, so no Swift test maps here.
/// </summary>
public sealed class PanelViewTests
{
    [Fact]
    public void testTheHeadsUpOffersStartSnoozeAndSkip() => Wpf.Run(() =>
    {
        var view = HeadsUpView.Build(SnapshotFixtures.HeadsUp());
        Assert.Equal(new List<string> { "Start now", "Snooze 5 min", "Skip · 1 today" }, ButtonNames(view));
        Assert.Equal(Tokens.Metric.PanelWidth, view.Width);
    });

    [Fact]
    public void testADeferredHeadsUpWidensAndExplainsItself() => Wpf.Run(() =>
    {
        var view = HeadsUpView.Build(SnapshotFixtures.HeadsUp(deferred: true));
        Assert.Equal(Tokens.Metric.PanelWidthDeferred, view.Width);
        Assert.Single(Descendants(view).OfType<InfoBadge>());
    });

    [Fact]
    public void testARunningMicroBreakHasNothingToStart() => Wpf.Run(() =>
    {
        var countIn = PanelHost.Build(SnapshotFixtures.MicroCountIn());
        Assert.Contains("Start now", ButtonNames(countIn));
        var running = PanelHost.Build(SnapshotFixtures.MicroRunning());
        Assert.DoesNotContain("Start now", ButtonNames(running));
        Assert.Contains("Snooze 5 min", ButtonNames(running));
    });

    [Fact]
    public void testTheToastOffersReversalAndDismiss() => Wpf.Run(() =>
    {
        var view = AwayToastView.Build(SnapshotFixtures.AwayToast());
        Assert.Equal(new List<string> { "I was sitting", "Dismiss" }, ButtonNames(view));
        Assert.Equal(Tokens.Metric.ToastWidth, view.Width);
    });

    private static List<string> ButtonNames(DependencyObject root) =>
        Descendants(root).OfType<MovezButton>().Select(button => AutomationProperties.GetName(button)).ToList();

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
