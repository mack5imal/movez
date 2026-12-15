using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Movez.App.DesignSystem;
using Movez.App.MenuBar;
using Movez.App.Settings;
using Movez.Core.Library;
using Movez.Core.Settings;
using Movez.Core.UI.DesignSystem;
using Movez.Core.UI.Settings;

namespace Movez.App.Tests.DesignSystem;

/// <summary>
/// The drawn controls announce themselves and take the keyboard where the Mac's do (DECISIONS 121):
/// named buttons that can be invoked, a switch with its state, text a screen reader can read, and
/// Tab reaching them only inside Settings, the notice and the flyout.
/// </summary>
public sealed class KeyboardAccessTests
{
    [Fact]
    public void testAButtonIsAnnouncedByItsTitleAndCanBeInvoked() => Wpf.Run(() =>
    {
        var presses = 0;
        var button = new MovezButton("Start now", ButtonKind.Primary, action: () => presses += 1);
        var peer = UIElementAutomationPeer.CreatePeerForElement(button);
        Assert.Equal(AutomationControlType.Button, peer.GetAutomationControlType());
        Assert.Equal("Start now", peer.GetName());
        ((IInvokeProvider)peer.GetPattern(PatternInterface.Invoke)).Invoke();
        Assert.Equal(1, presses);
    });

    [Fact]
    public void testAnUnnamedCapsuleIsNamedByItsText() => Wpf.Run(() =>
    {
        var capsule = new PressableCapsule(() => { }) { Child = new MovezText("Pause 30 min", MovezType.MenuRow, Tokens.Text) };
        capsule.Measure(new System.Windows.Size(400, 100));
        capsule.Arrange(new System.Windows.Rect(0, 0, 400, 100));
        Assert.Equal("Pause 30 min", UIElementAutomationPeer.CreatePeerForElement(capsule).GetName());
    });

    [Fact]
    public void testTheSwitchTogglesFromAutomation() => Wpf.Run(() =>
    {
        var changes = new List<bool>();
        var toggle = new MovezToggle("Sounds", isOn: false, changed: changes.Add);
        var peer = UIElementAutomationPeer.CreatePeerForElement(toggle);
        Assert.Equal("Sounds", peer.GetName());
        var provider = (IToggleProvider)peer.GetPattern(PatternInterface.Toggle);
        Assert.Equal(ToggleState.Off, provider.ToggleState);
        provider.Toggle();
        Assert.Equal(ToggleState.On, provider.ToggleState);
        Assert.Equal([true], changes);
    });

    [Fact]
    public void testDrawnTextIsReadable() => Wpf.Run(() =>
    {
        var text = new MovezText("March in place", MovezType.PanelTitle, Tokens.Text);
        var peer = UIElementAutomationPeer.CreatePeerForElement(text);
        Assert.Equal(AutomationControlType.Text, peer.GetAutomationControlType());
        Assert.Equal("March in place", peer.GetName());
    });

    [Fact]
    public void testTabReachesControlsOnlyInANavigableWindow() => Wpf.Run(() =>
    {
        var inside = new MovezButton("Save", ButtonKind.Secondary, action: () => { });
        var toggle = new MovezToggle("Sounds", isOn: true);
        var navigable = new StackPanel();
        navigable.Children.Add(inside);
        navigable.Children.Add(toggle);
        KeyboardAccess.SetNavigable(navigable, true);
        Assert.True(inside.Focusable);
        Assert.True(toggle.Focusable);

        var panelButton = new MovezButton("Snooze", ButtonKind.Secondary, action: () => { });
        var panel = new StackPanel();
        panel.Children.Add(panelButton);
        Assert.False(panelButton.Focusable, "a panel's buttons never take focus");
    });

    [Fact]
    public void testAFlyoutRebuildKeepsTheFocusedRow() => Wpf.Run(() =>
    {
        // The flyout is rebuilt on every coordinator tick while it is open, so a rebuild must leave
        // the keyboard user on the row they were on.
        var flyout = new TrayFlyout(_ => Rows("Take a break now", "Pause", "Settings…"), () => null);
        try
        {
            flyout.Open();
            flyout.UpdateLayout();
            var before = TabStops(flyout).ToList();
            Assert.Equal(3, before.Count);
            _ = Keyboard.Focus(before[1]);
            Assert.True(before[1].IsKeyboardFocused, "the second row takes focus");

            flyout.Rebuild();

            var after = TabStops(flyout).ToList();
            Assert.Equal(3, after.Count);
            Assert.NotSame(before[1], after[1]);
            Assert.True(after[1].IsKeyboardFocused, "the same row of the new content has focus");
        }
        finally
        {
            flyout.Dismiss();
            flyout.Close();
        }
    });

    [Fact]
    public void testASettingsChangeFromTheKeyboardKeepsTheFocusedSwitch() => Wpf.Run(() =>
    {
        const string name = "Wait while a fullscreen app is in front";
        var library = LibraryLoader.LoadBundled();
        using var viewModel = new SettingsViewModel(
            new SettingsStore(new InMemorySettingsBackend()),
            library,
            StrengthLibraryLoader.LoadBundled(library),
            new FakeLaunchAtLogin());
        using var controller = new SettingsWindowController(viewModel);
        controller.Show();
        try
        {
            var window = controller.Window;
            Assert.NotNull(window);
            window.Activate();
            window.UpdateLayout();
            var toggle = Switch(window, name);
            var wasOn = toggle.IsOn;
            _ = Keyboard.Focus(toggle);
            Assert.True(toggle.IsKeyboardFocused, "the switch takes focus");

            // Space on the focused switch, as a keyboard user flips it; the redraw is queued.
            toggle.Flip();
            Drain();

            var rebuilt = Switch(window, name);
            Assert.NotSame(toggle, rebuilt);
            Assert.NotEqual(wasOn, rebuilt.IsOn);
            Assert.True(rebuilt.IsKeyboardFocused, "the same switch in the rebuilt screen has focus");
        }
        finally
        {
            controller.Close();
        }
    });

    private static StackPanel Rows(params string[] titles)
    {
        var rows = new StackPanel();
        foreach (var title in titles)
        {
            rows.Children.Add(new MovezButton(title, ButtonKind.Secondary, action: () => { }));
        }
        return rows;
    }

    private static IEnumerable<UIElement> TabStops(DependencyObject root) =>
        Descendants(root).OfType<UIElement>().Where(element => element is MovezButton or MovezToggle && element.Focusable && element.IsVisible);

    private static MovezToggle Switch(DependencyObject root, string name) =>
        Descendants(root).OfType<MovezToggle>().Single(toggle => toggle.Label == name);

    /// <summary>Runs what the dispatcher has queued, such as the Settings screen's coalesced redraw.</summary>
    private static void Drain()
    {
        var frame = new DispatcherFrame();
        _ = Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background, () => frame.Continue = false);
        Dispatcher.PushFrame(frame);
    }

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
