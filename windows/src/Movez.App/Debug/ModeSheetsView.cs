using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Movez.App.DesignSystem;
using Movez.App.MenuBar;
using Movez.Core.Debug.Fixtures;
using Movez.Core.Modes;
using Movez.Core.UI.DesignSystem;
using Movez.Core.UI.MenuBar;

namespace Movez.App.Debug;

/// <summary>
/// The tray icon on its own, and the sheets that draw every mode's icon and badge: the mode-sheet
/// table of Swift's <c>SnapshotRenderer</c>.
/// </summary>
public static class ModeSheetSnapshot
{
    public static FrameworkElement? For(SnapshotSurface surface) => surface switch
    {
        SnapshotSurface.MenuIcon => SnapshotPlacement.Centred(MenuIconStripView.Build(new MenuIconStrip()), surface.Size()),
        SnapshotSurface.MenuIconStrength =>
            SnapshotPlacement.Centred(MenuIconStripView.Build(new MenuIconStrip(SnapshotFixtures.StrengthMode)), surface.Size()),
        SnapshotSurface.MenuIcons => MenuIconSheetView.Build(new MenuIconSheet(MenuBarMode.Sitting)),
        SnapshotSurface.MenuIconsPaused => MenuIconSheetView.Build(new MenuIconSheet(MenuBarMode.Paused)),
        SnapshotSurface.MenuIconsOffHours => MenuIconSheetView.Build(new MenuIconSheet(MenuBarMode.OffHours)),
        SnapshotSurface.ModeBadges => ModeBadgeSheetView.Build(),
        _ => null,
    };
}

/// <summary>
/// The tray icon in every mode at one moment, large enough to judge and then at its real size on a
/// light and a dark bar. The port of Swift's <c>MenuIconSheet</c>.
/// </summary>
public static class MenuIconSheetView
{
    public static readonly SnapshotSize Size = new(1280, 640);

    /// <summary>From the icon to its label, in the bar.</summary>
    public const double LabelGap = 5;

    private const double LargeSize = 138;

    public static FrameworkElement Build(MenuIconSheet sheet)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        var state = sheet.IconState;
        var cards = new Grid();
        var modes = SnapshotFixtures.SheetModes;
        for (var index = 0; index < modes.Count; index++)
        {
            if (index > 0)
            {
                cards.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(24) });
            }
            cards.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var card = Card(modes[index], state);
            Grid.SetColumn(card, index * 2);
            cards.Children.Add(card);
        }
        cards.HorizontalAlignment = HorizontalAlignment.Stretch;
        cards.Margin = new Thickness(0, 32, 0, 0);

        var actual = new MovezText("Actual size", MovezType.MenuTitle) { Margin = new Thickness(0, 36, 0, 0) };
        var light = Bar(state, Tokens.Backdrop.LightBar, Tokens.Backdrop.LightBarInk);
        light.Margin = new Thickness(0, 14, 0, 0);
        var dark = Bar(state, Tokens.Backdrop.DarkBar, Tokens.Backdrop.DarkBarInk);

        var content = StackView.V(0, StackAlignment.Start, new MovezText(sheet.Title, MovezType.PanelTitle), cards, actual, light, dark);
        return new Border
        {
            Width = Size.Width,
            Height = Size.Height,
            Padding = Layout.Insets(40, 56, 40, 56),
            Child = content,
        };
    }

    private static StackView Card(ModeDefinition definition, MenuBarState state)
    {
        var tile = new Grid { Height = 176, HorizontalAlignment = HorizontalAlignment.Stretch };
        tile.Children.Add(new Border
        {
            Background = TokenBrushes.Brush(Tokens.Panel),
            BorderBrush = TokenBrushes.Brush(Tokens.PanelBorder),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(Tokens.Radius.Menu),
        });
        var icon = Icon(definition, state, LargeSize, Tokens.Text);
        icon.HorizontalAlignment = HorizontalAlignment.Center;
        icon.VerticalAlignment = VerticalAlignment.Center;
        tile.Children.Add(icon);
        var badge = new ModeBadgeView(definition, ModeBadge.BadgeSize.Overlay, ModeBadge.Label.Name, MovezType.EyebrowOverlay);
        var card = StackView.V(14, StackAlignment.Start, badge, tile);
        card.HorizontalAlignment = HorizontalAlignment.Stretch;
        return card;
    }

    private static MenuBarIconView Icon(ModeDefinition definition, MenuBarState state, double size, MovezColor ink) =>
        new(state.Mode, state.ElapsedFraction, ModeGlyph.MenuBar(definition), size, ink);

    /// <summary>All four side by side for comparison; the tray shows one icon at a time.</summary>
    private static Border Bar(MenuBarState state, MovezColor background, MovezColor ink)
    {
        var items = StackView.H(22, StackAlignment.Center);
        foreach (var definition in SnapshotFixtures.SheetModes)
        {
            var item = StackView.H(LabelGap, StackAlignment.Center, Icon(definition, state, MenuBarIcon.PointSize, ink));
            if (state.LabelText.Length > 0)
            {
                item.Children.Add(SystemLabel(state.LabelText, ink));
            }
            items.Children.Add(item);
        }
        items.HorizontalAlignment = HorizontalAlignment.Right;
        items.VerticalAlignment = VerticalAlignment.Center;
        var bar = new Border
        {
            Height = 24,
            Padding = new Thickness(16, 0, 16, 0),
            Background = TokenBrushes.Brush(background),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            Child = items,
        };
        return bar;
    }

    /// <summary>
    /// The bar's own 13 pt medium face, not the app's: on the Mac the system font, here Windows'
    /// own UI face, which is what the taskbar sets its words in.
    /// </summary>
    private static TextBlock SystemLabel(string text, MovezColor ink) => new()
    {
        Text = text,
        FontFamily = new FontFamily("Segoe UI"),
        FontSize = 13,
        FontWeight = FontWeights.Medium,
        Foreground = TokenBrushes.Brush(ink),
        VerticalAlignment = VerticalAlignment.Center,
    };
}

/// <summary>
/// Every mode's badge at every size it is drawn, laid out like the design's sheet. The port of
/// Swift's <c>ModeBadgeSheet</c>; 100s and PT come from fixture definitions, and the app serves
/// neither.
/// </summary>
public static class ModeBadgeSheetView
{
    public static readonly SnapshotSize Size = new(1280, 1000);

    private static readonly (string Title, double Width)[] Columns =
    [
        ("GLYPH · 20 × 20 GRID, 1.8 STROKE", 220),
        ("OVERLAY EYEBROW · 22 / 18 PX", 270),
        ("PANEL EYEBROW · 13 / 11 PX", 250),
        ("DROPDOWN MODE ROW · 14 / 12 PX", 250),
        ("SETTINGS MODE CONTROL · 14 / 12 PX", 178),
    ];

    public static FrameworkElement Build()
    {
        var content = StackView.V(0, StackAlignment.Start,
            new MovezText("Mode badge · glyph + mode name", MovezType.PanelTitle),
            new MovezText("Accent glyph with the text color of its context. No color changes between modes.",
                MovezType.PanelBody, Tokens.Text2) { Margin = new Thickness(0, 6, 0, 0) });
        var header = Header();
        header.Margin = new Thickness(0, 28, 0, 12);
        content.Children.Add(header);
        foreach (var definition in SnapshotFixtures.SheetModes)
        {
            content.Children.Add(MovezDivider.Make());
            content.Children.Add(Row(definition));
        }
        content.Children.Add(MovezDivider.Make());
        var many = ManyModes();
        many.Margin = new Thickness(0, 24, 0, 0);
        content.Children.Add(many);
        return new Border
        {
            Width = Size.Width,
            Height = Size.Height,
            Padding = Layout.Insets(40, 56, 40, 56),
            Child = content,
        };
    }

    private static StackView Header()
    {
        var row = StackView.H(0, StackAlignment.Start);
        foreach (var (title, width) in Columns)
        {
            row.Children.Add(Layout.Frame(new MovezText(title, MovezType.SectionLabel, Tokens.Text3), width: width));
        }
        return row;
    }

    private static StackView Row(ModeDefinition definition)
    {
        // The dropdown pairs each mode with Movement, and Movement with Strength.
        var movement = SnapshotFixtures.MovementMode;
        var partner = definition.Id == movement.Id ? SnapshotFixtures.StrengthMode : definition;
        var glyph = new Border
        {
            Padding = new Thickness(2),
            CornerRadius = new CornerRadius(4),
            Background = TokenBrushes.Brush(Tokens.AccentTintBadge),
            Child = new ModeGlyphView(ModeGlyph.Badge(definition), 76),
        };
        var row = StackView.H(0, StackAlignment.Center,
            Layout.Frame(glyph, width: Columns[0].Width),
            Layout.Frame(new ModeBadgeView(definition, ModeBadge.BadgeSize.Overlay, ModeBadge.Label.BreakEyebrow), width: Columns[1].Width),
            Layout.Frame(new ModeBadgeView(definition, ModeBadge.BadgeSize.Panel, ModeBadge.Label.MicroBreakEyebrow), width: Columns[2].Width),
            Layout.Frame(new ModeSegmentedControlView([movement, partner], definition.Id, ModeSegmentedControl.Variant.Dropdown),
                width: Columns[3].Width, horizontal: HorizontalAlignment.Stretch),
            Layout.Frame(new ModeSegmentedControlView([definition], definition.Id), width: Columns[4].Width));
        row.Margin = new Thickness(0, 24, 0, 24);
        return row;
    }

    private static DockPanel ManyModes()
    {
        var words = Layout.Frame(StackView.V(8, StackAlignment.Start,
            new MovezText("WITH 3 OR 4 MODES", MovezType.SectionLabel, Tokens.Text3),
            new MovezText(
                "The dropdown collapses inactive modes to 36 pt glyph-only buttons, named for screen readers and in a tooltip. "
                    + "Settings always shows every name.",
                MovezType.PanelBody,
                Tokens.Text2)), width: 330);
        var guidance = new WeightGuidanceView { Width = 400, Margin = new Thickness(0, 10, 0, 0), HorizontalAlignment = HorizontalAlignment.Left };
        var controls = StackView.V(14, StackAlignment.Start,
            new ModeSegmentedControlView(SnapshotFixtures.SheetModes, SnapshotFixtures.StrengthMode.Id, ModeSegmentedControl.Variant.Dropdown),
            new ModeSegmentedControlView(SnapshotFixtures.SheetModes, SnapshotFixtures.StrengthMode.Id),
            guidance);
        // The controls take the width the words leave, so the dropdown's row spans it as SwiftUI's does.
        var dock = new DockPanel { LastChildFill = true, HorizontalAlignment = HorizontalAlignment.Stretch };
        words.Margin = new Thickness(0, 0, 40, 0);
        DockPanel.SetDock(words, Dock.Left);
        dock.Children.Add(words);
        dock.Children.Add(controls);
        return dock;
    }
}
