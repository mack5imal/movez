using Movez.Core.UI.DesignSystem;

namespace Movez.App.Panels;

/// <summary>
/// The panel header's fixed choices, which the design system pins: the dose line on a micro panel
/// is accent in every mode, as Swift's <c>PanelHeader.doseColor</c> is. The header's view is built
/// with the panel surfaces.
/// </summary>
public static partial class PanelHeader
{
    public static readonly MovezColor DoseColor = Tokens.Accent;

    public static readonly MovezTextStyle DoseStyle = MovezType.PanelDose;
}
