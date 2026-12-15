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

    /// <summary>
    /// Where keyboard focus sits inside <paramref name="root"/>, so it can be put back after the
    /// content is replaced; null when focus is elsewhere.
    /// </summary>
    /// <remarks>
    /// The flyout and Settings rebuild their content whenever what they show changes, as a SwiftUI
    /// body is re-evaluated. The focused control goes with the old content, so without this every
    /// rebuild (the flyout's runs every two seconds) would drop the keyboard user back to the start.
    /// </remarks>
    public static FocusPosition? RememberFocus(DependencyObject? root)
    {
        if (root is not Visual visual || Keyboard.FocusedElement is not Visual focused || !visual.IsAncestorOf(focused))
        {
            return null;
        }
        var stops = TabStops(root);
        var index = stops.FindIndex(stop => ReferenceEquals(stop, focused) || stop.IsAncestorOf(focused));
        return new FocusPosition(index, index >= 0 ? NameOf(stops[index]) : null);
    }

    /// <summary>
    /// Puts keyboard focus back on the control in <paramref name="root"/> that matches
    /// <paramref name="position"/>: the one with the same name nearest the old place in tab order,
    /// else the one at the same place, else the first.
    /// </summary>
    public static void RestoreFocus(DependencyObject root, FocusPosition? position)
    {
        ArgumentNullException.ThrowIfNull(root);
        if (position is not { } remembered)
        {
            return;
        }
        // The new content has not been laid out yet, and an element is not visible, so cannot take
        // focus, until it has.
        (root as UIElement)?.UpdateLayout();
        var stops = TabStops(root);
        if (stops.Count == 0)
        {
            return;
        }
        var target = string.IsNullOrEmpty(remembered.Name)
            ? null
            : stops.Select((stop, index) => (stop, index))
                .Where(entry => NameOf(entry.stop) == remembered.Name)
                .OrderBy(entry => Math.Abs(entry.index - remembered.Index))
                .Select(entry => entry.stop)
                .FirstOrDefault();
        target ??= remembered.Index >= 0 ? stops[Math.Min(remembered.Index, stops.Count - 1)] : stops[0];
        _ = Keyboard.Focus(target);
    }

    /// <summary>The controls under <paramref name="root"/> that Tab stops at, in visual order.</summary>
    private static List<UIElement> TabStops(DependencyObject root)
    {
        var stops = new List<UIElement>();
        CollectStops(root, stops);
        return stops;
    }

    private static void CollectStops(DependencyObject node, List<UIElement> stops)
    {
        if (node is UIElement element && element.Focusable && element.IsVisible && element.IsEnabled
            && KeyboardNavigation.GetIsTabStop(element))
        {
            stops.Add(element);
        }
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(node); index++)
        {
            CollectStops(VisualTreeHelper.GetChild(node, index), stops);
        }
    }

    private static string NameOf(UIElement element)
    {
        var name = AutomationProperties.GetName(element);
        return string.IsNullOrEmpty(name) ? SpokenText(element) : name;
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

/// <summary>Where keyboard focus was among a content's tab stops: its place in tab order and its name.</summary>
public readonly record struct FocusPosition(int Index, string? Name);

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
