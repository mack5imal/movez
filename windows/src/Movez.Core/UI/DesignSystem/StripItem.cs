namespace Movez.Core.UI.DesignSystem;

/// <summary>Where a column of the sequence strip stands. Swift's <c>StripItem.State</c>.</summary>
public enum StripItemState
{
    Done,
    Current,
    Upcoming,
}

/// <summary>One column of the sequence strip under the overlay.</summary>
/// <param name="SideIndex">For a per-side block in progress: 0 while the left half runs, 1 once the right does.</param>
/// <param name="Title">
/// The column's top line in place of its number: a strength break labels its columns "Warm-up",
/// "Set 1" and so on, and puts the move under the label.
/// </param>
public sealed record StripItem(int Number, string Name, StripItemState State, int? SideIndex = null, string? Title = null)
{
    /// <summary>What the column's top line reads.</summary>
    public string Heading => Title ?? Number.ToString(System.Globalization.CultureInfo.InvariantCulture);

    public int Id => Number;
}
