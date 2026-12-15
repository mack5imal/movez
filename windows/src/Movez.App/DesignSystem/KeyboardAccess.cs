using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Input;
using System.Windows.Media;

namespace Movez.App.DesignSystem;

/// <summary>
/// Keyboard and screen-reader access for the drawn controls (DECISIONS 121). SwiftUI's buttons,
/// toggles and menus are reachable from the keyboard and announced by VoiceOver for free; the
/// WPF port draws its own, so it has to say what each one is and let Tab reach it.
/// </summary>
/// <remarks>
/// Tab reaches a control only inside a window that sets <see cref="NavigableProperty"/>: Settings,
/// the notice and the tray flyout. The overlay keeps its own keys (the keyboard hook and its
/// window's handler) and the panels never take focus, so a focusable button there would be a way
/// for a key press to reach something the Mac never lets it reach.
/// </remarks>
public static class KeyboardAccess
{
    /// <summary>Whether the controls under an element take part in Tab navigation. Inherited, so a window sets it once.</summary>
    public static readonly DependencyProperty NavigableProperty = DependencyProperty.RegisterAttached(
        "Navigable",
        typeof(bool),
        typeof(KeyboardAccess),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.Inherits));

    public static bool GetNavigable(DependencyObject element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return (bool)element.GetValue(NavigableProperty);
    }

    public static void SetNavigable(DependencyObject element, bool value)
    {
        ArgumentNullException.ThrowIfNull(element);
        element.SetValue(NavigableProperty, value);
    }

    /// <summary>Whether <paramref name="key"/> presses a button: Space or Enter, as on a system button.</summary>
    public static bool Presses(Key key) => key is Key.Space or Key.Enter;

    /// <summary>
    /// The words drawn inside <paramref name="root"/>, in visual order: what a control with no name
    /// of its own is called, as SwiftUI names a button from its label.
    /// </summary>
    public static string SpokenText(DependencyObject root)
    {
        ArgumentNullException.ThrowIfNull(root);
        var words = new List<string>();
        Collect(root, words);
        return string.Join(" ", words);
    }

    private static void Collect(DependencyObject node, List<string> words)
    {
        if (node is MovezText text && !string.IsNullOrWhiteSpace(text.Content))
        {
            words.Add(text.Content);
            return;
        }
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(node); index++)
        {
            Collect(VisualTreeHelper.GetChild(node, index), words);
        }
    }
}

/// <summary>A drawn button as UI Automation sees it: a button that can be invoked, named by its label.</summary>
public sealed class PressableAutomationPeer : FrameworkElementAutomationPeer, IInvokeProvider
{
    public PressableAutomationPeer(PressableCapsule owner)
        : base(owner)
    {
    }

    protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Button;

    protected override string GetClassNameCore() => nameof(PressableCapsule);

    protected override string GetNameCore()
    {
        var name = base.GetNameCore();
        return string.IsNullOrEmpty(name) ? KeyboardAccess.SpokenText(Owner) : name;
    }

    public override object GetPattern(PatternInterface patternInterface) =>
        patternInterface == PatternInterface.Invoke ? this : base.GetPattern(patternInterface);

    public void Invoke()
    {
        if (!IsEnabled())
        {
            throw new ElementNotEnabledException();
        }
        ((PressableCapsule)Owner).Press();
    }
}

/// <summary>Drawn text as UI Automation sees it: a text element whose name is its words.</summary>
public sealed class MovezTextAutomationPeer : FrameworkElementAutomationPeer
{
    public MovezTextAutomationPeer(MovezText owner)
        : base(owner)
    {
    }

    protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Text;

    protected override string GetClassNameCore() => nameof(MovezText);

    protected override string GetNameCore()
    {
        var name = base.GetNameCore();
        return string.IsNullOrEmpty(name) ? ((MovezText)Owner).Content : name;
    }
}

/// <summary>The settings switch as UI Automation sees it: a toggle named by its row, with its state.</summary>
public sealed class MovezToggleAutomationPeer : FrameworkElementAutomationPeer, IToggleProvider
{
    public MovezToggleAutomationPeer(MovezToggle owner)
        : base(owner)
    {
    }

    public ToggleState ToggleState => ((MovezToggle)Owner).IsOn ? ToggleState.On : ToggleState.Off;

    protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Button;

    protected override string GetClassNameCore() => nameof(MovezToggle);

    public override object GetPattern(PatternInterface patternInterface) =>
        patternInterface == PatternInterface.Toggle ? this : base.GetPattern(patternInterface);

    public void Toggle()
    {
        if (!IsEnabled())
        {
            throw new ElementNotEnabledException();
        }
        ((MovezToggle)Owner).Flip();
    }
}
