using Movez.Core.UI.Panels;

namespace Movez.Core.Debug.Fixtures;

/// <summary>
/// What a panel snapshot is drawn from: the panel's view model and where on the desktop canvas the
/// panel sits. Swift's <c>PanelSnapshot</c>'s inputs, which <c>screen-states.json</c> records for
/// every heads-up, micro-break and toast surface.
/// </summary>
public sealed record PanelSnapshot(PanelViewModel ViewModel, PanelSnapshot.PanelPlacement Placement)
{
    /// <summary>Where the panel sits on its canvas: the heads-up and micro panels top centre, the toast top right.</summary>
    public enum PanelPlacement
    {
        TopCentre,
        TopRight,
    }
}
