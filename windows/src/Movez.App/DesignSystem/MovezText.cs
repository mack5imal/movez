using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;
using Movez.Core.UI.DesignSystem;

namespace Movez.App.DesignSystem;

/// <summary>One stretch of a <see cref="MovezText"/> in its own style and colour.</summary>
public sealed record TextSpan(string Text, MovezTextStyle Style, MovezColor Color);

/// <summary>
/// Text in one of the house styles, in one of the house colours. The port of Swift's
/// <c>MovezText</c> and its <c>movezType</c> modifier.
/// </summary>
/// <remarks>
/// A WPF <c>TextBlock</c> has no letter spacing, and the handoff tracks its eyebrows, names and
/// numerals, so this element lays its text out itself with <see cref="FormattedText"/>, which
/// shapes and kerns as DirectWrite does. Untracked text is drawn as one formatted block, wrapped to
/// the width it is given, with the style's line box (<see cref="MovezFonts.LineBox"/>). Tracked
/// text is wrapped by words and each line is drawn a character at a time, each character placed
/// where the kerned line puts it plus the tracking so far, which is what Core Text's tracking does.
/// Text is formatted in Ideal mode so glyph positions match the Mac's unhinted layout; the
/// renderer sets grayscale antialiasing on the root, since macOS has no subpixel antialiasing.
/// </remarks>
public sealed class MovezText : FrameworkElement
{
    private const double Unbounded = 1_000_000;

    private readonly List<TextSpan> spans;
    private List<string> trackedLines = [];
    private FormattedText? block;
    private double scale = 1;

    // The lines that fit the height the text was offered, once even its smallest scale overflows
    // it: Core Text then drops the lines that do not fit and ends the last one with an ellipsis.
    private int? fittingLines;

    // The width the last measure asked for, before layout rounding took a fraction of a pixel off it.
    private double measuredWidth;

    /// <summary>
    /// How far short of its measured width the text may be arranged and still lay out at that
    /// width. Layout rounding can take up to half a pixel off a desired size; without this a line
    /// that fitted when measured would wrap or truncate when arranged, which SwiftUI never does.
    /// </summary>
    private const double RoundingTolerance = 1;

    public MovezText(
        string content,
        MovezTextStyle style,
        MovezColor? color = null,
        TextAlignment alignment = TextAlignment.Left,
        int? lineLimit = null,
        double minimumScaleFactor = 1)
        : this([new TextSpan(style.Uppercase ? content.ToUpperInvariant() : content, style, color ?? Tokens.Text)],
               alignment, lineLimit, minimumScaleFactor)
    {
    }

    /// <summary>Several spans set as one paragraph, as Swift concatenates <c>Text</c> values.</summary>
    public MovezText(IReadOnlyList<TextSpan> spans, TextAlignment alignment = TextAlignment.Left, int? lineLimit = null,
        double minimumScaleFactor = 1)
    {
        ArgumentNullException.ThrowIfNull(spans);
        this.spans = [.. spans];
        Alignment = alignment;
        LineLimit = lineLimit;
        MinimumScaleFactor = minimumScaleFactor;
        SnapsToDevicePixels = false;
        // Text hugs its words, as SwiftUI's does; a frame around it decides where it sits.
        HorizontalAlignment = HorizontalAlignment.Left;
        VerticalAlignment = VerticalAlignment.Top;
    }

    /// <summary>The spans as set, so a test can tell which colour a label is drawn in.</summary>
    protected override System.Windows.Automation.Peers.AutomationPeer OnCreateAutomationPeer() => new MovezTextAutomationPeer(this);

    public IReadOnlyList<TextSpan> Spans => spans;

    /// <summary>The words as drawn, uppercased already when the style asks for capitals.</summary>
    public string Content => string.Concat(spans.Select(span => span.Text));

    /// <summary>The first span's style, which sets the line box for the paragraph.</summary>
    public MovezTextStyle TextStyle => spans[0].Style;

    public TextAlignment Alignment { get; }

    /// <summary>Null lets the text wrap onto as many lines as it needs.</summary>
    public int? LineLimit { get; }

    /// <summary>The line limit, lowered to the lines that fit when the text overflows its height.</summary>
    /// <summary>How far below its pitch each line of the block is set, in points.</summary>
    private double[] lineShifts = [0];

    private int? EffectiveLineLimit => (LineLimit, fittingLines) switch
    {
        ({ } limit, { } fitting) => Math.Min(limit, fitting),
        (null, { } fitting) => fitting,
        (var limit, null) => limit,
    };

    /// <summary>
    /// Below 1, text too long for its lines shrinks towards this fraction of its size instead of
    /// being cut off with an ellipsis.
    /// </summary>
    public double MinimumScaleFactor { get; }

    public bool Underline { get; init; }

    /// <summary>
    /// Slanted, as SwiftUI's <c>.italic()</c> slants the notice's notes. Manrope has no italic,
    /// so both platforms draw an oblique of the upright face.
    /// </summary>
    public bool Italic { get; init; }

    /// <summary>A strikethrough in this colour, as a finished strip block draws its name.</summary>
    public MovezColor? Strikethrough { get; init; }

    private bool Tracked => spans.Count == 1 && TextStyle.Tracking != 0;

    private MovezTextStyle ScaledStyle => TextStyle with { Size = TextStyle.Size * scale };

    /// <summary>The distance from the element's top to the first line's baseline.</summary>
    public double FirstBaseline
    {
        get
        {
            return MovezFonts.LineAscent(ScaledStyle);
        }
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var width = double.IsInfinity(availableSize.Width) ? Unbounded : Math.Max(0, availableSize.Width);
        if (TextTuning.Current.Blur > 0 && Effect is null)
        {
            Effect = new BlurEffect
            {
                Radius = TextTuning.Current.Blur / PixelsPerDip,
                KernelType = KernelType.Gaussian,
                RenderingBias = RenderingBias.Quality,
            };
        }
        scale = 1;
        fittingLines = null;
        var size = Layout(width);
        // SwiftUI's minimumScaleFactor, as the Mac's snapshots show it. Text that needs more lines
        // than its limit is set at the minimum scale, not at the largest that would fit: the
        // overlay's long name is drawn at half size though about 0.6 would have fitted. Text taller
        // than the height it is offered takes the largest scale, in hundredths, that fits it, and
        // when even the minimum does not, it keeps the lines that fit and ends with an ellipsis.
        if (MinimumScaleFactor < 1 && LineLimit is { } limit && LineCount(width) > limit)
        {
            scale = MinimumScaleFactor;
            size = Layout(width);
        }
        var height = availableSize.Height + RoundingTolerance;
        if (!double.IsInfinity(availableSize.Height) && size.Height > height)
        {
            while (scale > MinimumScaleFactor && size.Height > height)
            {
                scale = Math.Max(MinimumScaleFactor, Math.Round(scale - 0.01, 2));
                size = Layout(width);
            }
            if (size.Height > height)
            {
                var style = ScaledStyle;
                fittingLines = Math.Max(1, (int)Math.Floor((availableSize.Height + MovezFonts.LineSpacing(style)) / MovezFonts.LineBox(style)));
                size = Layout(width);
            }
        }
        measuredWidth = size.Width;
        return size;
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var width = finalSize.Width < measuredWidth && measuredWidth - finalSize.Width <= RoundingTolerance
            ? measuredWidth
            : finalSize.Width;
        Layout(width);
        return finalSize;
    }

    private int LineCount(double width)
    {
        if (Tracked)
        {
            return WrapTracked(width).Count;
        }
        var probe = Format(width, limitLines: false);
        return (int)Math.Round(probe.Height / MovezFonts.LineBox(ScaledStyle));
    }

    private Size Layout(double width)
    {
        var style = ScaledStyle;
        if (Tracked)
        {
            block = null;
            trackedLines = WrapTracked(width);
            if (EffectiveLineLimit is { } limit && trackedLines.Count > limit)
            {
                trackedLines = [.. trackedLines.Take(limit)];
            }
            var widest = trackedLines.Count == 0 ? 0 : trackedLines.Max(TrackedWidth);
            return new Size(Math.Min(widest, width), Math.Max(1, trackedLines.Count) * MovezFonts.LineBox(style));
        }

        block = Format(width, limitLines: true);
        var lines = Math.Max(1, (int)Math.Round(block.Height / MovezFonts.LineBox(style)));
        // SwiftUI adds the line spacing between lines, never after the last one, and Core Text
        // sets each later line's baseline on the next whole point down: the Mac's snapshots put a
        // 13 pt / 1.45 paragraph's second line 0.9 pt below its 19.09 pt pitch, its sixth 0.55.
        var pitch = MovezFonts.LineBox(style);
        var ascent = MovezFonts.LineAscent(style);
        lineShifts = [.. Enumerable.Range(0, lines).Select(line => line == 0
            ? 0
            : Math.Ceiling(ascent + line * pitch - 1e-6) - (ascent + line * pitch))];
        var height = lines * (pitch - MovezFonts.LineSpacing(style)) + (lines - 1) * MovezFonts.LineSpacing(style) + lineShifts[^1];
        var blockWidth = width >= Unbounded ? block.WidthIncludingTrailingWhitespace : Math.Min(width, block.WidthIncludingTrailingWhitespace);
        return new Size(Math.Ceiling(blockWidth * 100) / 100, height);
    }

    private FormattedText Format(double width, bool limitLines)
    {
        var first = spans[0];
        var style = ScaledStyle;
        var text = new FormattedText(
            Content,
            CultureInfo.InvariantCulture,
            FlowDirection.LeftToRight,
            MovezFonts.Typeface(style),
            style.Size,
            TokenBrushes.Brush(first.Color),
            null,
            TextFormattingMode.Ideal,
            PixelsPerDip)
        {
            LineHeight = MovezFonts.LineBox(style),
            TextAlignment = Alignment,
        };
        if (width < Unbounded)
        {
            text.MaxTextWidth = Math.Max(1, width);
        }
        if (limitLines && EffectiveLineLimit is { } limit)
        {
            text.MaxLineCount = limit;
            text.Trimming = TextTrimming.CharacterEllipsis;
        }

        var start = 0;
        foreach (var span in spans)
        {
            if (span.Text.Length > 0)
            {
                text.SetFontWeight(MovezFonts.Weight(span.Style.Weight), start, span.Text.Length);
                text.SetFontSize(span.Style.Size * scale, start, span.Text.Length);
                text.SetForegroundBrush(TokenBrushes.Brush(span.Color), start, span.Text.Length);
            }
            start += span.Text.Length;
        }
        if (Italic)
        {
            text.SetFontStyle(FontStyles.Italic);
        }
        if (Underline)
        {
            text.SetTextDecorations(TextDecorations.Underline);
        }
        if (Strikethrough is { } strike)
        {
            var decoration = new TextDecoration(TextDecorationLocation.Strikethrough, new Pen(TokenBrushes.Brush(strike), 1), 0,
                TextDecorationUnit.FontRecommended, TextDecorationUnit.Pixel);
            text.SetTextDecorations(new TextDecorationCollection([decoration]));
        }
        return text;
    }

    private double PixelsPerDip => VisualTreeHelper.GetDpi(this).PixelsPerDip;

    /// <summary>A line set without tracking, for its kerned character positions.</summary>
    private FormattedText Plain(string line) => new(
        line,
        CultureInfo.InvariantCulture,
        FlowDirection.LeftToRight,
        MovezFonts.Typeface(ScaledStyle),
        ScaledStyle.Size,
        TokenBrushes.Brush(spans[0].Color),
        null,
        TextFormattingMode.Ideal,
        PixelsPerDip);

    /// <summary>Core Text adds the tracking after every character, the last one included.</summary>
    private double TrackedWidth(string line) =>
        Plain(line).WidthIncludingTrailingWhitespace + line.Length * ScaledStyle.Tracking;

    /// <summary>Greedy word wrap, measuring each candidate line with its tracking.</summary>
    private List<string> WrapTracked(double width)
    {
        var lines = new List<string>();
        foreach (var paragraph in Content.Split('\n'))
        {
            var current = "";
            foreach (var word in paragraph.Split(' '))
            {
                // Core Text may break a line after a hyphen inside a word ("rear-foot- / elevated"),
                // so each hyphenated piece is a place the line can end.
                var pieces = HyphenatedPieces(word);
                for (var index = 0; index < pieces.Count; index++)
                {
                    var joiner = index == 0 && current.Length > 0 ? " " : "";
                    var candidate = current + joiner + pieces[index];
                    if (current.Length > 0 && TrackedWidth(candidate) > width)
                    {
                        lines.Add(current);
                        current = pieces[index];
                    }
                    else
                    {
                        current = candidate;
                    }
                }
            }
            lines.Add(current);
        }
        return lines;
    }

    /// <summary>A word cut after each hyphen that has a letter on both sides: "rear-", "foot-", "elevated".</summary>
    private static List<string> HyphenatedPieces(string word)
    {
        var pieces = new List<string>();
        var start = 0;
        for (var index = 1; index < word.Length - 1; index++)
        {
            if (word[index] == '-' && char.IsLetter(word[index - 1]) && char.IsLetter(word[index + 1]))
            {
                pieces.Add(word[start..(index + 1)]);
                start = index + 1;
            }
        }
        pieces.Add(word[start..]);
        return pieces;
    }

    /// <summary>The calibrated shift of every glyph below its line's baseline, in points.</summary>
    private double GlyphOffset => TextTuning.Current.BaselineOffset / PixelsPerDip;

    /// <summary>
    /// Draws formatted text, outlined in its own colour when the calibration emboldens it, which
    /// stands in for the dilation macOS's font smoothing gives every glyph. Text of several colours
    /// is never outlined, since its outline could only take one.
    /// </summary>
    private void Draw(DrawingContext drawingContext, FormattedText text, Point origin, Brush? brush)
    {
        var embolden = TextTuning.Current.Embolden;
        if (embolden <= 0 || brush is null)
        {
            drawingContext.DrawText(text, origin);
            return;
        }
        drawingContext.DrawGeometry(brush, new Pen(brush, embolden / PixelsPerDip) { LineJoin = PenLineJoin.Round }, text.BuildGeometry(origin));
    }

    /// <summary>Text that overhangs its frame is drawn whole, as SwiftUI draws it.</summary>
    protected override Geometry? GetLayoutClip(Size layoutSlotSize) => null;

    protected override void OnRender(DrawingContext drawingContext)
    {
        ArgumentNullException.ThrowIfNull(drawingContext);
        if (block is not null)
        {
            var x = Alignment switch
            {
                // A block wider than the element (MaxTextWidth unset) is placed by its own width.
                TextAlignment.Center when block.MaxTextWidth == 0 => (ActualWidth - block.WidthIncludingTrailingWhitespace) / 2,
                TextAlignment.Right when block.MaxTextWidth == 0 => ActualWidth - block.WidthIncludingTrailingWhitespace,
                _ => 0,
            };
            if (block.MaxTextWidth > 0 && Math.Abs(block.MaxTextWidth - ActualWidth) > RoundingTolerance && ActualWidth > 0)
            {
                // Layout rounding can arrange text a fraction narrower than it measured; it keeps
                // the measured width then, or a short line such as "SQT-04" would be cut to "SQT-…".
                block.MaxTextWidth = ActualWidth < measuredWidth && measuredWidth - ActualWidth <= RoundingTolerance
                    ? measuredWidth
                    : ActualWidth;
            }
            var top = MovezFonts.LineAscent(ScaledStyle) - block.Baseline + GlyphOffset;
            var blockBrush = spans.Count == 1 ? TokenBrushes.Brush(spans[0].Color) : null;
            if (lineShifts.All(shift => shift < 0.01))
            {
                Draw(drawingContext, block, new Point(x, top), blockBrush);
                return;
            }
            // Each line drawn at its own shift, clipped to its own band of the block.
            const double Reach = 10_000;
            var pitch = MovezFonts.LineBox(ScaledStyle);
            for (var line = 0; line < lineShifts.Length; line++)
            {
                var bandTop = line == 0 ? -Reach : line * pitch + lineShifts[line];
                var bandBottom = line == lineShifts.Length - 1 ? Reach : (line + 1) * pitch + lineShifts[line + 1];
                drawingContext.PushClip(new RectangleGeometry(new Rect(-Reach, bandTop, 2 * Reach, bandBottom - bandTop)));
                Draw(drawingContext, block, new Point(x, top + lineShifts[line]), blockBrush);
                drawingContext.Pop();
            }
            return;
        }

        var style = ScaledStyle;
        var lineBox = MovezFonts.LineBox(style);
        var brush = TokenBrushes.Brush(spans[0].Color);
        for (var row = 0; row < trackedLines.Count; row++)
        {
            var line = trackedLines[row];
            var plain = Plain(line);
            var lineWidth = TrackedWidth(line);
            var originX = Alignment switch
            {
                TextAlignment.Center => (ActualWidth - lineWidth) / 2,
                TextAlignment.Right => ActualWidth - lineWidth,
                _ => 0,
            };
            var y = row * lineBox;
            for (var index = 0; index < line.Length; index++)
            {
                var character = line[index].ToString();
                if (character == " ")
                {
                    continue;
                }
                var bounds = plain.BuildHighlightGeometry(new Point(0, 0), index, 1)?.Bounds ?? Rect.Empty;
                var left = bounds.IsEmpty ? 0 : bounds.Left;
                var glyph = new FormattedText(character, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                    MovezFonts.Typeface(style), style.Size, brush, null, TextFormattingMode.Ideal, PixelsPerDip);
                var glyphTop = y + MovezFonts.LineAscent(style) - glyph.Baseline + GlyphOffset;
                Draw(drawingContext, glyph, new Point(originX + left + index * style.Tracking, glyphTop), brush);
            }
            if (Underline || Strikethrough is not null)
            {
                var baseline = y + FirstBaseline;
                var lineY = Underline ? baseline + style.Size * 0.1 : baseline - style.Size * 0.3;
                var pen = new Pen(Strikethrough is { } strike ? TokenBrushes.Brush(strike) : brush, 1);
                drawingContext.DrawLine(pen, new Point(originX, lineY), new Point(originX + lineWidth, lineY));
            }
        }
    }
}
