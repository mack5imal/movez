using System.Windows;
using System.Windows.Automation;
using System.Windows.Media;
using Movez.Core.Modes;
using Movez.Core.UI.DesignSystem;

namespace Movez.App.DesignSystem;

/// <summary>A mode glyph's vectors as WPF geometry: the port of Swift's <c>ModeGlyph.cgPath(in:)</c>.</summary>
public static class ModeGlyphGeometry
{
    /// <summary>The glyph scaled into <paramref name="rect"/>, centred, for the badge and the tray icon alike.</summary>
    public static Geometry Path(ModeGlyph glyph, Rect rect)
    {
        ArgumentNullException.ThrowIfNull(glyph);
        var scale = Math.Min(rect.Width, rect.Height) / ModeGlyph.Grid;
        var origin = new Point(
            rect.X + rect.Width / 2 - ModeGlyph.Grid * scale / 2,
            rect.Y + rect.Height / 2 - ModeGlyph.Grid * scale / 2);
        Point Map(GridPoint grid) => new(origin.X + grid.X * scale, origin.Y + grid.Y * scale);

        var geometry = new StreamGeometry();
        using (var context = geometry.Open())
        {
            var current = new GridPoint(0, 0);
            var open = false;
            foreach (var element in glyph.Elements)
            {
                switch (element)
                {
                    case ModeGlyph.Element.Move move:
                        context.BeginFigure(Map(move.To), false, false);
                        open = true;
                        current = move.To;
                        break;
                    case ModeGlyph.Element.Line line:
                        EnsureOpen(context, ref open, Map(current));
                        context.LineTo(Map(line.To), true, true);
                        current = line.To;
                        break;
                    case ModeGlyph.Element.Curve curve:
                        EnsureOpen(context, ref open, Map(current));
                        context.BezierTo(Map(curve.Control1), Map(curve.Control2), Map(curve.To), true, true);
                        current = curve.To;
                        break;
                    case ModeGlyph.Element.Corner corner:
                        EnsureOpen(context, ref open, Map(current));
                        var (start, end, clockwise) = ModeGlyph.CornerTangents(current, corner.At, corner.Then, corner.Radius);
                        context.LineTo(Map(start), true, true);
                        context.ArcTo(Map(end), new Size(corner.Radius * scale, corner.Radius * scale), 0, false,
                            clockwise ? SweepDirection.Clockwise : SweepDirection.Counterclockwise, true, true);
                        current = end;
                        break;
                    case ModeGlyph.Element.RoundedRect rounded:
                        AddRoundedRect(context, rounded, Map, scale);
                        // Core Graphics leaves the current point at the rectangle's start.
                        current = new GridPoint(rounded.Box.X + rounded.Radius, rounded.Box.Y);
                        open = false;
                        break;
                    default:
                        break;
                }
            }
        }
        geometry.Freeze();
        return geometry;
    }

    private static void EnsureOpen(StreamGeometryContext context, ref bool open, Point at)
    {
        if (!open)
        {
            context.BeginFigure(at, false, false);
            open = true;
        }
    }

    private static void AddRoundedRect(StreamGeometryContext context, ModeGlyph.Element.RoundedRect rounded, Func<GridPoint, Point> map, double scale)
    {
        var box = rounded.Box;
        var r = rounded.Radius;
        var radius = new Size(r * scale, r * scale);
        context.BeginFigure(map(new GridPoint(box.X + r, box.Y)), false, true);
        context.LineTo(map(new GridPoint(box.X + box.Width - r, box.Y)), true, true);
        context.ArcTo(map(new GridPoint(box.X + box.Width, box.Y + r)), radius, 0, false, SweepDirection.Clockwise, true, true);
        context.LineTo(map(new GridPoint(box.X + box.Width, box.Y + box.Height - r)), true, true);
        context.ArcTo(map(new GridPoint(box.X + box.Width - r, box.Y + box.Height)), radius, 0, false, SweepDirection.Clockwise, true, true);
        context.LineTo(map(new GridPoint(box.X + r, box.Y + box.Height)), true, true);
        context.ArcTo(map(new GridPoint(box.X, box.Y + box.Height - r)), radius, 0, false, SweepDirection.Clockwise, true, true);
        context.LineTo(map(new GridPoint(box.X, box.Y + r)), true, true);
        context.ArcTo(map(new GridPoint(box.X + r, box.Y)), radius, 0, false, SweepDirection.Clockwise, true, true);
    }

    /// <summary>The round-capped, round-joined pen every glyph is stroked with.</summary>
    public static Pen Pen(Brush brush, double width) => new(brush, width)
    {
        StartLineCap = PenLineCap.Round,
        EndLineCap = PenLineCap.Round,
        LineJoin = PenLineJoin.Round,
    };
}

/// <summary>A glyph stroked at the design's weight for its size. The port of Swift's <c>ModeGlyphView</c>.</summary>
public sealed class ModeGlyphView : FrameworkElement
{
    public ModeGlyphView(ModeGlyph? glyph, double size, MovezColor? color = null)
    {
        Glyph = glyph;
        Size = size;
        Color = color ?? Tokens.Accent;
        Width = size;
        Height = size;
        HorizontalAlignment = HorizontalAlignment.Left;
        VerticalAlignment = VerticalAlignment.Top;
    }

    public ModeGlyph? Glyph { get; }

    public double Size { get; }

    public MovezColor Color { get; }

    protected override void OnRender(DrawingContext drawingContext)
    {
        ArgumentNullException.ThrowIfNull(drawingContext);
        if (Glyph is null)
        {
            return;
        }
        drawingContext.DrawGeometry(null, ModeGlyphGeometry.Pen(TokenBrushes.Brush(Color), ModeGlyph.BadgeStroke(Size)),
            ModeGlyphGeometry.Path(Glyph, new Rect(0, 0, Size, Size)));
    }
}

/// <summary>
/// The mode badge: the glyph in accent, then the name or eyebrow. Everything it shows comes from
/// the core <see cref="ModeBadge"/>, which a test reads without drawing.
/// </summary>
public sealed class ModeBadgeView : StackView
{
    public ModeBadgeView(ModeBadge badge)
        : base(System.Windows.Controls.Orientation.Horizontal, ModeBadge.Gap(Checked(badge).Size), StackAlignment.Center, Parts(badge))
    {
        Badge = badge;
        AutomationProperties.SetName(this, badge.LabelKind == ModeBadge.Label.GlyphOnly ? badge.Definition.DisplayName : badge.Text);
    }

    public ModeBadgeView(ModeDefinition definition, ModeBadge.BadgeSize size = ModeBadge.BadgeSize.Panel,
        ModeBadge.Label label = ModeBadge.Label.BreakEyebrow, MovezTextStyle? style = null)
        : this(new ModeBadge(definition, size, label, style))
    {
    }

    public ModeBadge Badge { get; }

    private static ModeBadge Checked(ModeBadge badge)
    {
        ArgumentNullException.ThrowIfNull(badge);
        return badge;
    }

    private static UIElement[] Parts(ModeBadge badge)
    {
        var glyph = new ModeGlyphView(badge.Glyph, ModeBadge.GlyphSize(badge.Size), badge.GlyphColor);
        return badge.LabelKind == ModeBadge.Label.GlyphOnly
            ? [glyph]
            : [glyph, new MovezText(badge.Text, badge.ResolvedStyle, badge.TextColor, lineLimit: 1)];
    }
}

/// <summary>
/// The mode control: a segmented control whose segments are each mode's badge. Settings always
/// shows every name; the dropdown is narrower, so past two modes its inactive segments collapse to
/// glyph-only buttons, each still named for screen readers and in its tooltip.
/// </summary>
public sealed class ModeSegmentedControlView : CapsuleBorder
{
    public ModeSegmentedControlView(
        IReadOnlyList<ModeDefinition> definitions,
        string selection,
        ModeSegmentedControl.Variant variant = ModeSegmentedControl.Variant.Settings,
        Action<string>? select = null)
    {
        ArgumentNullException.ThrowIfNull(definitions);
        var collapses = ModeSegmentedControl.CollapsesInactive(variant, definitions.Count);
        var dropdown = variant == ModeSegmentedControl.Variant.Dropdown;
        Background = TokenBrushes.Brush(Tokens.AccentTintSegmented);
        Padding = new Thickness(3);
        if (dropdown)
        {
            HorizontalAlignment = HorizontalAlignment.Stretch;
        }

        var row = new System.Windows.Controls.Grid();
        var column = 0;
        foreach (var definition in definitions)
        {
            var selected = definition.Id == selection;
            var collapsed = collapses && !selected;
            var color = selected ? Tokens.Ink : Tokens.Text2;
            var badge = new ModeBadge(
                definition,
                dropdown ? ModeBadge.BadgeSize.Dropdown : ModeBadge.BadgeSize.Settings,
                collapsed ? ModeBadge.Label.GlyphOnly : ModeBadge.Label.Name,
                MovezType.Segment)
            {
                TextColor = color,
                GlyphColor = color,
            };
            var horizontal = collapsed ? 0 : dropdown ? 8 : 14;
            var segment = new PressableCapsule(() => select?.Invoke(definition.Id))
            {
                Background = selected ? TokenBrushes.Brush(Tokens.Accent) : Brushes.Transparent,
                Padding = new Thickness(horizontal, 6, horizontal, 6),
                Child = new ModeBadgeView(badge) { HorizontalAlignment = HorizontalAlignment.Center },
                ToolTip = definition.DisplayName,
            };
            if (collapsed)
            {
                segment.Width = ModeSegmentedControl.CollapsedWidth;
            }
            // The dropdown's row spans the menu, so its named segments share the width rather
            // than huddling at the leading edge.
            var share = dropdown && !collapsed;
            if (share)
            {
                segment.HorizontalAlignment = HorizontalAlignment.Stretch;
            }
            AutomationProperties.SetName(segment, ModeSegmentedControl.Announcement(definition));
            row.ColumnDefinitions.Add(new System.Windows.Controls.ColumnDefinition
            {
                Width = share ? new GridLength(1, GridUnitType.Star) : GridLength.Auto,
            });
            if (dropdown && column > 0)
            {
                segment.Margin = new Thickness(2, 0, 0, 0);
            }
            System.Windows.Controls.Grid.SetColumn(segment, column++);
            row.Children.Add(segment);
        }
        Child = row;
    }
}
