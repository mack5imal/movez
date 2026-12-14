using System.Windows;
using Movez.App.DesignSystem;
using Movez.Core.Library;
using Movez.Core.Settings;
using Movez.Core.UI.DesignSystem;
using Movez.Core.UI.Settings;

namespace Movez.App.Settings;

/// <summary>
/// The STRENGTH section, shown in place of MOVEMENTS while Strength is the mode. The port of
/// Swift's <c>StrengthSettingsSection</c>.
/// </summary>
/// <remarks>
/// Every control here writes a strength key and nothing else, so trying Strength never disturbs
/// the movement setup the user will come back to.
/// </remarks>
public static class StrengthSettingsSection
{
    public const string BreaksSub = "Later breaks that day are end-range breaks.";

    public static FrameworkElement Build(SettingsViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        var settings = viewModel.Settings;
        return SettingsSection.Make("Strength",
            new SettingsRow("Equipment on hand", StrengthEquipmentChips.Make(settings.StrengthEquipment, viewModel.ToggleStrengthEquipment)),
            new SettingsRow("Solid wall nearby",
                new MovezToggle("Solid wall nearby", settings.StrengthSolidWallNearby, changed: viewModel.SetStrengthSolidWallNearby)),
            new SettingsRow("Strength breaks a day",
                Options.Segmented(SettingsViewModel.StrengthBreaksOptions, settings.StrengthBreaksPerDay, viewModel.SetStrengthBreaksPerDay),
                sub: BreaksSub),
            new SettingsRow("Difficulty cap",
                Options.Segmented(SettingsViewModel.DifficultyOptions, settings.StrengthDifficultyCap, viewModel.SetStrengthDifficultyCap)),
            new SettingsRow("Focus",
                Options.SelectField(SettingsViewModel.StrengthFocusOptions, settings.StrengthFocus, viewModel.SetStrengthFocus,
                    minWidth: 200, accessibilityName: "Focus")),
            new SettingsRow("Excluded moves", Row.Make(12,
                new MovezText(viewModel.StrengthExcludedLine, MovezType.SettingsRow, Tokens.Text2),
                SettingsLinkButton.Make("Browse library…", viewModel.OpenStrengthLibrary))),
            new WeightGuidanceView());
    }
}

/// <summary>Dumbbells · Kettlebell, as chips. Shared by the section and the first-switch sheet.</summary>
public static class StrengthEquipmentChips
{
    public static StackView Make(IReadOnlySet<StrengthEquipment> selected, Action<StrengthEquipment> toggle)
    {
        ArgumentNullException.ThrowIfNull(selected);
        ArgumentNullException.ThrowIfNull(toggle);
        return Row.Make(8, [.. SettingsViewModel.StrengthEquipmentOptions.Select(item =>
            (UIElement)new Chip(item.DisplayName(), selected.Contains(item), () => toggle(item)))]);
    }
}

/// <summary>
/// Every strength move, searchable, with a switch to take any of them out of rotation. The
/// Strength counterpart of <see cref="LibraryBrowserSheet"/>, over the strength library and its own
/// buckets.
/// </summary>
public static class StrengthLibraryBrowserSheet
{
    public static FrameworkElement Build(SettingsViewModel viewModel, ViewMemory memory)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        ArgumentNullException.ThrowIfNull(memory);
        var chips = new List<UIElement>
        {
            new Chip("All", viewModel.StrengthLibraryBucket is null, () => viewModel.StrengthLibraryBucket = null),
        };
        foreach (var chip in viewModel.StrengthBucketChips)
        {
            var bucket = chip.Bucket;
            var view = new Chip(RawValues.Of(bucket), viewModel.StrengthLibraryBucket == bucket, () => viewModel.StrengthLibraryBucket = bucket)
            {
                ToolTip = chip.Name,
            };
            System.Windows.Automation.AutomationProperties.SetName(view, chip.Name);
            chips.Add(view);
        }
        var header = new SpacedRow(8,
            new MovezText(viewModel.StrengthExcludedLine, MovezType.SettingsRow, Tokens.Text2),
            new MovezText(viewModel.StrengthShownLine, MovezType.Version, Tokens.Text3),
            minimumGap: 8);
        var top = LibraryBrowserSheet.Top(memory.SearchField(viewModel.LibrarySearch, text => viewModel.LibrarySearch = text), chips, header);

        var rows = new List<UIElement>();
        foreach (var movement in viewModel.MatchingStrengthMovements())
        {
            var excluded = viewModel.IsStrengthExcluded(movement.Id);
            var id = movement.Id;
            var row = new System.Windows.Controls.Border
            {
                Child = LibraryRow.MovementRow(id, 68, movement.Name, viewModel.StrengthMeta(movement), excluded,
                    new MovezToggle($"Include {movement.Name}", !excluded, changed: on => viewModel.SetStrengthExcluded(id, !on))),
                Padding = new Thickness(0, 9, 0, 9),
                Opacity = excluded ? 0.75 : 1,
                HorizontalAlignment = HorizontalAlignment.Stretch,
            };
            rows.Add(row);
            rows.Add(MovezDivider.Make(Tokens.RuleSettings));
        }
        var list = LibraryBrowserSheet.List(rows, memory, "strength-library");
        return new SheetShell("Strength library", LibraryBrowserSheet.Width, LibraryBrowserSheet.Height,
        [
            top,
            MovezDivider.Make(Tokens.RuleSettings),
            list,
            MovezDivider.Make(Tokens.RuleSettings),
            SheetActions.Make(() => viewModel.OpenSheet = null),
        ], grows: list);
    }
}

/// <summary>
/// The questions Strength needs answered before its first break, asked the first time it is
/// chosen, from Settings or from the dropdown. The port of Swift's <c>StrengthSetupSheet</c>.
/// </summary>
/// <remarks>
/// The answers are held in a draft until Switch to Strength, so Not now leaves every setting and
/// the mode exactly as they were. Switch to Strength is never disabled: an owner with no weights
/// still gets bodyweight strength breaks.
/// </remarks>
public static class StrengthSetupSheet
{
    public const double Width = 540;

    /// <summary>Where the sheet's top edge sits in the window, as the design places it.</summary>
    public const double Top = 110;

    public const string Intro =
        "Short strength breaks keep you strong through long desk days. Each takes about 5 minutes: a warm-up, three sets with your own weights, and a cool-down. Any later breaks that day are end-range stretches with no weights.";

    public static FrameworkElement Build(SettingsViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        var draft = viewModel.StrengthSetupDraft;
        void Update(Func<StrengthSetupChoices, StrengthSetupChoices> change) =>
            viewModel.StrengthSetupDraft = change(viewModel.StrengthSetupDraft);

        var intro = new MovezText(Intro, MovezType.PanelBody, Tokens.Text2) { Margin = new Thickness(0, 0, 0, 4) };
        var guidance = new WeightGuidanceView { Margin = new Thickness(0, 4, 0, 0) };
        var rows = new UIElement[]
        {
            intro,
            new SettingsRow("Equipment on hand", StrengthEquipmentChips.Make(draft.Equipment, viewModel.ToggleSetupEquipment)),
            new SettingsRow("Solid wall nearby",
                new MovezToggle("Solid wall nearby", draft.SolidWallNearby, changed: on => Update(choices => choices with { SolidWallNearby = on }))),
            new SettingsRow("Strength breaks a day",
                Options.Segmented(SettingsViewModel.StrengthBreaksOptions, draft.BreaksPerDay,
                    count => Update(choices => choices with { BreaksPerDay = count }))),
            new SettingsRow("Difficulty cap",
                Options.Segmented(SettingsViewModel.DifficultyOptions, draft.DifficultyCap,
                    cap => Update(choices => choices with { DifficultyCap = cap }))),
            guidance,
        };
        foreach (var row in rows)
        {
            if (row is FrameworkElement element)
            {
                element.HorizontalAlignment = HorizontalAlignment.Stretch;
            }
        }
        var stack = StackView.V(11, StackAlignment.Start, rows);
        stack.HorizontalAlignment = HorizontalAlignment.Stretch;

        var switchButton = new MovezButton("Switch to Strength", ButtonKind.Primary, action: viewModel.ConfirmStrengthSetupSheet)
        {
            IsEnabled = SettingsViewModel.StrengthSetupCanConfirm,
        };
        var footer = new SpacedRow(12,
            new MovezText("Movement stays on until you switch.", MovezType.Version, Tokens.Text3),
            Row.Make(12, switchButton, new MovezButton("Not now", ButtonKind.Secondary, action: viewModel.DeclineStrengthSetup)),
            minimumGap: 12);

        return new SheetShell("Set up Strength", Width, null,
        [
            Layout.Pad(stack, Layout.Insets(16, 20, 18, 20)),
            MovezDivider.Make(Tokens.RuleSettings),
            Layout.Pad(footer, Layout.Insets(14, 20, 16, 20)),
        ]);
    }
}
