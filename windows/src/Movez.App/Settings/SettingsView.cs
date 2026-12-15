using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Movez.App.DesignSystem;
using Movez.Core.Library;
using Movez.Core.Modes;
using Movez.Core.UI.DesignSystem;
using Movez.Core.UI.Settings;

namespace Movez.App.Settings;

/// <summary>
/// The whole settings window: its own title bar, the scrolling sections, the footer, and whatever
/// sheet is open over the top. The port of Swift's <c>SettingsScreen</c>.
/// </summary>
/// <remarks>
/// The sheets are drawn inside the window rather than as separate windows. It keeps every pixel in
/// the app's palette, and it is what lets each one be snapshotted. The screen is rebuilt from its
/// view model whenever that publishes, as a SwiftUI body is re-evaluated; what a rebuild must not
/// lose (scroll positions, the search field being typed into) is kept in a <see cref="ViewMemory"/>.
/// </remarks>
public sealed class SettingsScreen : Border
{
    public const double ScreenWidth = 760;
    public const double DefaultHeight = 700;
    public const double TitleBarHeight = 52;

    private readonly SettingsViewModel viewModel;
    private readonly IRunningApplications applications;
    private readonly ViewMemory memory = new();
    private bool rebuildQueued;

    /// <summary>A change other than the debug inspector's is waiting, so the next redraw must be whole.</summary>
    private bool fullRebuildPending;

    /// <summary>Where the debug section's content sits in the current tree; null while it is collapsed.</summary>
    private Border? debugHost;

    /// <param name="viewModel">What the window shows.</param>
    /// <param name="height">
    /// The window is a fixed 700 tall; only the debug snapshot renders it longer, so the whole
    /// expanded section can be seen at once instead of scrolled.
    /// </param>
    /// <param name="applications">Where the fullscreen exceptions sheet finds apps to name.</param>
    public SettingsScreen(SettingsViewModel viewModel, double height = DefaultHeight, IRunningApplications? applications = null)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        this.viewModel = viewModel;
        this.applications = applications ?? new RunningApplications();
        Width = ScreenWidth;
        Height = height;
        HorizontalAlignment = HorizontalAlignment.Left;
        VerticalAlignment = VerticalAlignment.Top;
        Background = TokenBrushes.Brush(Tokens.PanelSolid);
        Rebuild();
        viewModel.PropertyChanged += OnChanged;
        Unloaded += (_, _) => viewModel.PropertyChanged -= OnChanged;
        Loaded += (_, _) =>
        {
            viewModel.PropertyChanged -= OnChanged;
            viewModel.PropertyChanged += OnChanged;
        };
    }

    public SettingsViewModel ViewModel => viewModel;

    /// <summary>
    /// A burst of changes (a sheet closing and the store it wrote republishing) is drawn once, on
    /// the next turn of the dispatcher, so a control is never replaced inside its own click.
    /// </summary>
    /// <remarks>
    /// The debug inspector republishes with every coordinator publish, about every two seconds
    /// while it is open. Replacing the whole window that often would drop a scroller's drag, strand
    /// an open select menu and re-enumerate processes under the exceptions sheet, so a burst that
    /// is only the inspector's redraws just the debug section in place.
    /// </remarks>
    private void OnChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(SettingsViewModel.Debug))
        {
            fullRebuildPending = true;
        }
        if (rebuildQueued)
        {
            return;
        }
        rebuildQueued = true;
        Dispatcher.BeginInvoke(() =>
        {
            rebuildQueued = false;
            var full = fullRebuildPending || debugHost is null;
            fullRebuildPending = false;
            if (full)
            {
                Rebuild();
            }
            else
            {
                RefreshDebug();
            }
        });
    }

    /// <summary>Replaces only the debug section's content; the inspector's scroll offset is kept in <see cref="memory"/>.</summary>
    private void RefreshDebug()
    {
        if (debugHost is not null)
        {
            debugHost.Child = SettingsView.DebugContent(viewModel, memory);
        }
    }

    /// <summary>
    /// Replaces the whole screen. Keyboard focus is put back on the equivalent control afterwards, as
    /// the scroll offset is, so a change made from the keyboard does not send the next Tab back to the top.
    /// </summary>
    private void Rebuild()
    {
        var focus = KeyboardAccess.RememberFocus(Child);
        var root = new Grid();
        var column = new Grid();
        column.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        column.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        column.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var title = TitleBar("Movez settings");
        var sections = new ScrollArea(SettingsView.Build(viewModel, memory, out debugHost), memory.Offset("settings"),
            offset => memory.Remember("settings", offset));
        var footer = SettingsFooter.Build(viewModel);
        Grid.SetRow(sections, 1);
        Grid.SetRow(footer, 2);
        column.Children.Add(title);
        column.Children.Add(sections);
        column.Children.Add(footer);
        root.Children.Add(column);

        if (viewModel.OpenSheet is { } sheet)
        {
            root.Children.Add(new Border { Background = TokenBrushes.Brush(Tokens.Dim) });
            root.Children.Add(SheetContent(sheet));
        }
        else
        {
            memory.Forget("library");
            memory.Forget("strength-library");
        }
        Child = root;
        KeyboardAccess.RestoreFocus(root, focus);
    }

    private FrameworkElement SheetContent(SettingsViewModel.Sheet sheet)
    {
        var view = sheet switch
        {
            SettingsViewModel.Sheet.WorkingHours => WorkingHoursPopover.Build(viewModel),
            SettingsViewModel.Sheet.Library => LibraryBrowserSheet.Build(viewModel, memory),
            SettingsViewModel.Sheet.Exceptions => FullscreenExceptionsSheet.Build(viewModel, applications),
            SettingsViewModel.Sheet.ModeLibrary => StrengthLibraryBrowserSheet.Build(viewModel, memory),
            _ => StrengthSetupSheet.Build(viewModel),
        };
        if (sheet == SettingsViewModel.Sheet.ModeSetup)
        {
            view.HorizontalAlignment = HorizontalAlignment.Center;
            view.VerticalAlignment = VerticalAlignment.Top;
            view.Margin = new Thickness(0, StrengthSetupSheet.Top, 0, 0);
            return view;
        }
        // A ZStack centres its sheet, landing its origin on a whole pixel at 2x.
        return Centred(view);
    }

    /// <summary>Centres a sheet in the window as SwiftUI's ZStack does, its origin on a whole pixel at 2x.</summary>
    private static CentringPanel Centred(FrameworkElement view)
    {
        view.HorizontalAlignment = HorizontalAlignment.Left;
        view.VerticalAlignment = VerticalAlignment.Top;
        var host = new CentringPanel();
        host.Children.Add(view);
        return host;
    }

    /// <summary>The window's own title bar: the title centred in 52 pt over a rule.</summary>
    public static FrameworkElement TitleBar(string title)
    {
        var bar = new Grid { Height = TitleBarHeight, VerticalAlignment = VerticalAlignment.Top };
        bar.Children.Add(new MovezText(title, MovezType.MenuTitle, Tokens.Text, TextAlignment.Center)
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        });
        var rule = MovezDivider.Make(Tokens.RuleSettings);
        rule.VerticalAlignment = VerticalAlignment.Bottom;
        bar.Children.Add(rule);
        return bar;
    }
}

/// <summary>A panel that centres its one child at the child's own size, rounding its origin to a whole pixel at 2x.</summary>
internal sealed class CentringPanel : Panel
{
    protected override Size MeasureOverride(Size availableSize)
    {
        foreach (UIElement child in InternalChildren)
        {
            child.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        }
        return new Size(0, 0);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        foreach (UIElement child in InternalChildren)
        {
            var size = child.DesiredSize;
            if (child is FrameworkElement element)
            {
                size = new Size(double.IsNaN(element.Width) ? size.Width : element.Width,
                    double.IsNaN(element.Height) ? size.Height : element.Height);
            }
            var x = Math.Round((finalSize.Width - size.Width) / 2 * 2) / 2;
            var y = Math.Round((finalSize.Height - size.Height) / 2 * 2) / 2;
            child.Arrange(new Rect(x, y, size.Width, size.Height));
        }
        return finalSize;
    }
}

/// <summary>
/// The sections, in the order the brief puts them, with the mode chooser first and the chosen
/// mode's own section in place of the other's. The port of Swift's <c>SettingsView</c>.
/// </summary>
public static class SettingsView
{
    /// <param name="debugHost">
    /// The container the debug section's content is placed in, so the window can refresh that alone
    /// when only the inspector changes; null when the section is collapsed.
    /// </param>
    public static FrameworkElement Build(SettingsViewModel viewModel, ViewMemory memory, out Border? debugHost)
    {
        debugHost = null;
        ArgumentNullException.ThrowIfNull(viewModel);
        ArgumentNullException.ThrowIfNull(memory);
        var settings = viewModel.Settings;
        var parts = new List<UIElement>
        {
            Mode(viewModel),
            SettingsSection.Rule(),
            Schedule(viewModel),
            SettingsSection.Rule(),
            ModeSettings(viewModel),
            SettingsSection.Rule(),
            StayOutOfTheWay(viewModel),
            SettingsSection.Rule(),
            General(viewModel),
        };
        if (settings.DebugExpanded)
        {
            parts.Add(SettingsSection.Rule());
            // A bare border adds nothing to the layout; it is only a place to swap the content.
            debugHost = new Border { Child = DebugContent(viewModel, memory) };
            parts.Add(SettingsSection.Make("Debug", debugHost));
        }
        foreach (var part in parts)
        {
            ((FrameworkElement)part).HorizontalAlignment = HorizontalAlignment.Stretch;
        }
        var stack = StackView.V(0, StackAlignment.Start, [.. parts]);
        stack.HorizontalAlignment = HorizontalAlignment.Stretch;
        var padded = Layout.Pad(stack, Layout.Insets(24, 32, 24, 32));
        padded.HorizontalAlignment = HorizontalAlignment.Stretch;
        return padded;
    }

    /// <summary>The debug section's content: the tools when there are any, otherwise the empty container.</summary>
    public static FrameworkElement DebugContent(SettingsViewModel viewModel, ViewMemory memory)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        ArgumentNullException.ThrowIfNull(memory);
        var content = viewModel.Debug is { } debug
            ? DebugSection.Build(debug, viewModel.DebugActions, memory)
            : DebugContainer();
        // The section stretches its rows; the content inside the host must stretch the same way.
        content.HorizontalAlignment = HorizontalAlignment.Stretch;
        return content;
    }

    private static Grid Mode(SettingsViewModel viewModel) =>
        SettingsSection.Make("Mode",
            new SettingsRow("Break mode",
                new ModeSegmentedControlView(SettingsViewModel.ModeOptions, viewModel.Settings.Mode.Definition().Id,
                    ModeSegmentedControl.Variant.Settings, viewModel.RequestMode),
                sub: "Switch any day. Your schedule and today’s stats carry over."));

    /// <summary>
    /// The selected mode's own section, looked up by its settings group rather than by asking
    /// which mode is on.
    /// </summary>
    private static FrameworkElement ModeSettings(SettingsViewModel viewModel) =>
        GroupSections.TryGetValue(viewModel.Settings.Mode.Definition().SettingsGroup.Id, out var build)
            ? build(viewModel)
            : Movements(viewModel);

    /// <summary>Each settings group's own section, by the group's id; Movements is the default.</summary>
    private static readonly Dictionary<string, Func<SettingsViewModel, FrameworkElement>> GroupSections =
        new(StringComparer.Ordinal)
        {
            [ModeSettingsGroup.Strength.Id] = StrengthSettingsSection.Build,
        };

    private static Grid Schedule(SettingsViewModel viewModel)
    {
        var settings = viewModel.Settings;
        var rows = new List<UIElement>
        {
            new SettingsRow("Preset", Options.Segmented(SettingsViewModel.PresetOptions, settings.Preset, viewModel.SetPreset)),
        };
        if (settings.Preset == PresetId.Custom)
        {
            rows.Add(new SettingsRow("Sit for", new StepperField(viewModel.CustomSitLabel,
                () => viewModel.StepCustomMinutes(-1), () => viewModel.StepCustomMinutes(1))));
        }
        if (settings.MicroToggleAvailable)
        {
            rows.Add(new SettingsRow(viewModel.MicroRowLabel,
                new MovezToggle(viewModel.MicroRowLabel, settings.MicroEnabled, changed: viewModel.SetMicroEnabled),
                detail: SettingsViewModel.MicroRowDetail));
        }
        rows.Add(new SettingsRow("Working hours", Row.Make(12,
            new MovezText(viewModel.WorkingHoursSummary, MovezType.SettingsRow, Tokens.Text2),
            SettingsLinkButton.Make("Edit", viewModel.BeginEditingHours))));
        return SettingsSection.Make("Schedule", [.. rows]);
    }

    private static Grid Movements(SettingsViewModel viewModel)
    {
        var settings = viewModel.Settings;
        var chips = SettingsViewModel.EquipmentOptions.Select(item =>
            (UIElement)new Chip(item.DisplayName(), settings.Equipment.Contains(item), () => viewModel.ToggleEquipment(item)));
        return SettingsSection.Make("Movements",
            new SettingsRow("Equipment on hand", Row.Make(8, [.. chips])),
            Toggle("A wall I can lean on", settings.WallAvailable, viewModel.SetWallAvailable),
            Toggle("Floor space I'm willing to use", settings.FloorAvailable, viewModel.SetFloorAvailable),
            Toggle("Stairs nearby", settings.StairsAvailable, viewModel.SetStairsAvailable),
            new SettingsRow("Difficulty cap", Options.Segmented(SettingsViewModel.DifficultyOptions, settings.DifficultyCap, viewModel.SetDifficultyCap)),
            new SettingsRow("Excluded movements", Row.Make(12,
                new MovezText(viewModel.ExcludedLine, MovezType.SettingsRow, Tokens.Text2),
                SettingsLinkButton.Make("Browse library…", () => viewModel.OpenSheet = SettingsViewModel.Sheet.Library))),
            new SettingsRow("Focus", Options.SelectField(SettingsViewModel.FocusOptions, settings.Focus, viewModel.SetFocus,
                accessibilityName: "Focus")));
    }

    private static Grid StayOutOfTheWay(SettingsViewModel viewModel)
    {
        var settings = viewModel.Settings;
        return SettingsSection.Make("Stay out of the way",
            Toggle("Wait while the microphone is in use", settings.SuppressMic, viewModel.SetSuppressMic),
            Toggle("Wait while the screen is shared or recorded", settings.SuppressCapture, viewModel.SetSuppressCapture),
            new SettingsRow("Wait while a fullscreen app is in front",
                new MovezToggle("Wait while a fullscreen app is in front", settings.SuppressFullscreen, changed: viewModel.SetSuppressFullscreen),
                link: (viewModel.ExceptionsLine, () => viewModel.OpenSheet = SettingsViewModel.Sheet.Exceptions)),
            new SettingsRow("Count me away after", Options.SelectField(SettingsViewModel.AwayOptions, settings.AwayThresholdMinutes,
                viewModel.SetAwayMinutes, minWidth: 92, accessibilityName: "Count me away after")),
            new SettingsRow("When I'm away", Options.Segmented(SettingsViewModel.AwayBehaviourOptions, settings.AwayBehaviour, viewModel.SetAwayBehaviour)));
    }

    private static Grid General(SettingsViewModel viewModel)
    {
        var settings = viewModel.Settings;
        var rows = new List<UIElement>
        {
            Toggle("Sounds", settings.SoundsEnabled, viewModel.SetSounds),
            // Bound to the view model's launch-at-login service: on Windows a Run registry value.
            Toggle("Launch at login", settings.LaunchAtLogin, viewModel.SetLaunchAtLogin),
        };
        if (viewModel.LaunchAtLoginError is { } error)
        {
            rows.Add(new MovezText(error, MovezType.Version, Tokens.Text3));
        }
        rows.Add(new SettingsRow("Health, safety and terms", SettingsLinkButton.Make("Read…", viewModel.OpenNotice),
            detail: viewModel.NoticeDetail));
        return SettingsSection.Make("General", [.. rows]);
    }

    private static SettingsRow Toggle(string label, bool isOn, Action<bool> set) =>
        new(label, new MovezToggle(label, isOn, changed: set));

    /// <summary>
    /// What the disclosure shows when there are no debug tools to show: a snapshot render, or the
    /// window before the coordinator exists.
    /// </summary>
    public static FrameworkElement DebugContainer()
    {
        var box = new Border
        {
            Height = 96,
            BorderBrush = TokenBrushes.Brush(Tokens.RuleSettings),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(Tokens.Radius.Settings),
            HorizontalAlignment = HorizontalAlignment.Stretch,
        };
        System.Windows.Automation.AutomationProperties.SetName(box, "Debug tools");
        return box;
    }
}

/// <summary>
/// The bar along the bottom: the debug disclosure on the left, what is installed on the right.
/// The port of Swift's <c>SettingsFooter</c>.
/// </summary>
public static class SettingsFooter
{
    public const string DebugLabel = "Debug · time scale, signal injectors, state inspector";

    public static FrameworkElement Build(SettingsViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        var expanded = viewModel.Settings.DebugExpanded;
        var chevron = new SymbolView(expanded ? Symbol.ChevronDown : Symbol.ChevronRight, 8, MovezFontWeight.Semibold, Tokens.Text3);
        var disclosure = new PressableCapsule(() => viewModel.SetDebugExpanded(!viewModel.Settings.DebugExpanded))
        {
            Background = Brushes.Transparent,
            Child = Row.Make(6, chevron, new MovezText(DebugLabel, MovezType.Version, Tokens.Text3)),
        };
        System.Windows.Automation.AutomationProperties.SetName(disclosure, DebugLabel);
        var row = new SpacedRow(12, disclosure, new MovezText(viewModel.VersionLine, MovezType.Version, Tokens.Text3), minimumGap: 16);
        var padded = Layout.Pad(row, new Thickness(32, 12, 32, 12));
        padded.HorizontalAlignment = HorizontalAlignment.Stretch;
        var footer = StackView.V(0, StackAlignment.Start, MovezDivider.Make(Tokens.RuleSettings), padded);
        footer.HorizontalAlignment = HorizontalAlignment.Stretch;
        return footer;
    }
}
