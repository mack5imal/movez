using System.Windows;
using Movez.App.DesignSystem;
using Movez.Core.UI.DesignSystem;
using Movez.Core.UI.Panels;

namespace Movez.App.Panels;

// design: micro-panel
// design: strength-micro

/// <summary>
/// The micro-break, in its two moments: the thirty-second count-in, and the minute itself. The
/// port of Swift's <c>MicroBreakView</c>.
/// </summary>
/// <remarks>
/// The same shell as the heads-up panel and no screen dim: a micro-break is meant to be done
/// without leaving whatever is on screen behind. Both modes share it: the header carries the mode
/// badge, and a strength move's dose line, so nothing here depends on which mode built the break
/// (design/HANDOFF.md, "micro-panel" and "strength-micro").
/// </remarks>
public static class MicroBreakView
{
    public static FrameworkElement Build(PanelViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        return new PanelShell([PanelHeader.Make(viewModel), Actions(viewModel)], Tokens.Metric.PanelWidth);
    }

    /// <summary>The count-in offers Start now; once the movement is running there is nothing to start.</summary>
    private static StackView Actions(PanelViewModel viewModel) => ActionRow.Make(
        viewModel.Phase == PanelPhase.MicroCountIn
            ? new MovezButton("Start now", ButtonKind.Primary, action: viewModel.StartNow)
            : null,
        new MovezButton("Snooze 5 min", ButtonKind.Secondary, action: viewModel.Snooze),
        SkipLink.Make(viewModel));
}

/// <summary>Whichever panel the view model is currently being: the heads-up minute, or the micro-break. Swift's <c>PanelHost</c>.</summary>
public static class PanelHost
{
    public static FrameworkElement Build(PanelViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        return viewModel.Phase == PanelPhase.HeadsUp ? HeadsUpView.Build(viewModel) : MicroBreakView.Build(viewModel);
    }
}
