namespace Movez.Core.UI.DesignSystem;

/// <summary>
/// The design tokens a view model reads. Swift's <c>Tokens</c> also holds the colours and type,
/// which belong to the app; only the numbers that decide a view model's output live here.
/// </summary>
public static partial class Tokens
{
    public static partial class Metric
    {
        /// <summary>The heads-up, micro-break and toast panels' width, in points.</summary>
        public const double PanelWidth = 400;

        /// <summary>The deferred heads-up widens to fit its badge.</summary>
        public const double PanelWidthDeferred = 420;
    }
}
