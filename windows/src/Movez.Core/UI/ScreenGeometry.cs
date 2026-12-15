namespace Movez.Core.UI;

/// <summary>
/// A rectangle on the desktop in physical pixels, in Windows' coordinates: the origin is the top-left
/// of the primary display, y grows downwards, and a display left of or above the primary one has
/// negative coordinates.
/// </summary>
/// <remarks>
/// Doubles rather than integers so the placement maths can be written as the Mac writes it, in
/// fractional points, and rounded only where the Mac rounds.
/// </remarks>
public readonly record struct ScreenRect(double X, double Y, double Width, double Height)
{
    public double MinX => X;

    public double MinY => Y;

    public double MaxX => X + Width;

    public double MaxY => Y + Height;

    public double MidX => X + (Width / 2);

    public double MidY => Y + (Height / 2);

    /// <summary>
    /// Half-open, as <c>NSRect.contains</c> is: a point on the right or bottom edge belongs to the
    /// display beyond it, so two displays side by side never both claim the pointer.
    /// </summary>
    public bool Contains(ScreenPoint point) =>
        point.X >= MinX && point.X < MaxX && point.Y >= MinY && point.Y < MaxY;

    /// <summary>Shrinks the rectangle by <paramref name="dx"/> on the left and right and <paramref name="dy"/> top and bottom; negative values grow it. <c>NSRect.insetBy</c>.</summary>
    public ScreenRect InsetBy(double dx, double dy) => new(X + dx, Y + dy, Width - (dx * 2), Height - (dy * 2));
}

/// <summary>A point on the desktop in physical pixels, in the coordinates of <see cref="ScreenRect"/>.</summary>
public readonly record struct ScreenPoint(double X, double Y);

/// <summary>
/// One display as Windows reports it: its whole bounds, its working area (the bounds less the
/// taskbar and any docked toolbars), its effective DPI and whether it is the primary display.
/// The Windows counterpart of an <c>NSScreen</c>'s <c>frame</c>, <c>visibleFrame</c> and
/// <c>backingScaleFactor</c>.
/// </summary>
public readonly record struct MonitorLayout(ScreenRect Bounds, ScreenRect WorkArea, double Dpi, bool IsPrimary = false)
{
    /// <summary>The standard DPI that a scale of 100% means.</summary>
    public const double StandardDpi = 96;

    /// <summary>Physical pixels per device-independent pixel on this display: 1 at 100%, 1.5 at 150%.</summary>
    public double Scale => Dpi > 0 ? Dpi / StandardDpi : 1;
}
