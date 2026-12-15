using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using Movez.App.DesignSystem;
using Movez.Core.UI.DesignSystem;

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
}
