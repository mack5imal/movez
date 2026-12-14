using System.Windows;
using Movez.App.DesignSystem;
using Movez.Core.UI.Panels;

namespace Movez.App.Panels;

// design: headsup
// design: strength-headsup

/// <summary>
/// The minute before a break: a 64 pt disc draining beside three lines of text, and the three
/// things the user may do about it. The port of Swift's <c>HeadsUpView</c>.
/// </summary>
/// <remarks>
/// Drawn from the panel's view model and rebuilt when it changes, as SwiftUI rebuilds its body.
/// The measurements are the Swift view's and the handoff's (design/HANDOFF.md, "headsup" and
/// "strength-headsup"): the panel widens to 420 when the deferred badge sits between the text and
/// the actions, and Snooze is left out once no snoozes remain.
/// </remarks>
public static class HeadsUpView
{
    public static FrameworkElement Build(PanelViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        var content = new List<UIElement> { PanelHeader.Make(viewModel) };
        if (viewModel.DeferredBadge is { } badge)
        {
            content.Add(new InfoBadge(badge));
        }
        content.Add(ActionRow.Make(
            new MovezButton("Start now", ButtonKind.Primary, action: viewModel.StartNow),
            viewModel.ShowSnooze ? new MovezButton("Snooze 5 min", ButtonKind.Secondary, action: viewModel.Snooze) : null,
            SkipLink.Make(viewModel)));
        return new PanelShell(content, viewModel.PanelWidth);
    }
}
