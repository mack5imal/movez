using System.Windows;
using Movez.App.DesignSystem;
using Movez.Core.Scheduler;
using Movez.Core.UI.DesignSystem;
using Movez.Core.UI.Settings;

namespace Movez.App.Settings;

/// <summary>
/// One window a day, seven days, with a switch for the days movez should stay quiet on. The port
/// of Swift's <c>WorkingHoursPopover</c>.
/// </summary>
/// <remarks>
/// Times are chosen from fifteen-minute steps rather than typed: a working day that starts at
/// 09:07 is not a thing anyone means, and a select field can wear the app's palette where a time
/// picker cannot.
/// </remarks>
public static class WorkingHoursPopover
{
    public const int StepMinutes = 15;
    public const double Width = 460;

    public static IReadOnlyList<(int Value, string Label)> StartOptions =>
        Enumerable.Range(0, 24 * 60 / StepMinutes).Select(step => step * StepMinutes)
            .Select(minutes => (minutes, DayHours.LabelFor(minutes))).ToList();

    /// <summary>The end of a day may be midnight itself, which no start may be.</summary>
    public static IReadOnlyList<(int Value, string Label)> EndOptions =>
        [.. StartOptions.Skip(1), (24 * 60, "24:00")];

    public static FrameworkElement Build(SettingsViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        var rows = WorkingHours.DisplayOrder.Select(weekday => (UIElement)DayRow(viewModel, weekday - 1)).ToList();
        if (viewModel.HoursError is { } error)
        {
            var message = new MovezText(error, MovezType.Version, Tokens.Warn) { Margin = new Thickness(0, 2, 0, 0) };
            rows.Add(message);
        }
        foreach (var row in rows)
        {
            if (row is FrameworkElement element && row is not MovezText)
            {
                element.HorizontalAlignment = HorizontalAlignment.Stretch;
            }
        }
        var days = StackView.V(8, StackAlignment.Start, [.. rows]);
        days.HorizontalAlignment = HorizontalAlignment.Stretch;
        return new SheetShell("Working hours", Width, null,
        [
            Layout.Pad(days, Layout.Insets(14, 20, 4, 20)),
            SheetActions.Make(viewModel.ApplyHours, "Apply", () => viewModel.OpenSheet = null),
        ]);
    }

    private static SpacedRow DayRow(SettingsViewModel viewModel, int index)
    {
        var day = viewModel.HoursDraft.Days[index];
        var name = WorkingHours.ShortNames[index];

        void Update(Func<DayHours, DayHours> change)
        {
            var draft = viewModel.HoursDraft;
            draft.SetDay(index, change(draft.Days[index]));
            viewModel.HoursDraft = draft;
        }

        var toggle = new MovezToggle(name, day.Enabled, changed: on => Update(hours => hours with { Enabled = on }));
        var label = Layout.Frame(new MovezText(name, MovezType.SettingsRow, day.Enabled ? Tokens.Text : Tokens.Text3), width: 40);
        var start = Options.SelectField(StartOptions, day.StartMinutes, minutes => Update(hours => hours with { StartMinutes = minutes }),
            minWidth: 96, accessibilityName: $"{name} start");
        var end = Options.SelectField(EndOptions, day.EndMinutes, minutes => Update(hours => hours with { EndMinutes = minutes }),
            minWidth: 96, accessibilityName: $"{name} end");
        var times = Row.Make(12, start, new MovezText("–", MovezType.SettingsRow, Tokens.Text3), end);
        var row = new SpacedRow(12, Row.Make(12, toggle, label), times, minimumGap: 8)
        {
            Opacity = day.Enabled ? 1 : 0.55,
        };
        return row;
    }
}

/// <summary>
/// An <c>HStack</c> whose leading and trailing groups are pushed apart by a <c>Spacer</c>: the
/// leading group at the left edge, the trailing one at the right, with at least
/// <c>minimumGap</c> plus the stack's spacing on either side of the spacer between them.
/// </summary>
public sealed class SpacedRow : System.Windows.Controls.Panel
{
    private readonly UIElement leading;
    private readonly UIElement trailing;
    private readonly double gap;

    public SpacedRow(double spacing, UIElement leading, UIElement trailing, double minimumGap = 0)
    {
        this.leading = leading;
        this.trailing = trailing;
        gap = minimumGap + 2 * spacing;
        HorizontalAlignment = HorizontalAlignment.Stretch;
        VerticalAlignment = VerticalAlignment.Top;
        Children.Add(leading);
        Children.Add(trailing);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var unbounded = new Size(double.PositiveInfinity, double.PositiveInfinity);
        trailing.Measure(unbounded);
        var leadingWidth = double.IsInfinity(availableSize.Width)
            ? double.PositiveInfinity
            : Math.Max(0, availableSize.Width - trailing.DesiredSize.Width - gap);
        leading.Measure(new Size(leadingWidth, double.PositiveInfinity));
        var height = Math.Max(leading.DesiredSize.Height, trailing.DesiredSize.Height);
        var width = double.IsInfinity(availableSize.Width)
            ? leading.DesiredSize.Width + gap + trailing.DesiredSize.Width
            : availableSize.Width;
        return new Size(width, height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        double Centred(UIElement child) => Math.Round((finalSize.Height - child.DesiredSize.Height) / 2 * 2) / 2;
        leading.Arrange(new Rect(0, Centred(leading), leading.DesiredSize.Width, leading.DesiredSize.Height));
        var width = trailing.DesiredSize.Width;
        trailing.Arrange(new Rect(finalSize.Width - width, Centred(trailing), width, trailing.DesiredSize.Height));
        return finalSize;
    }

    protected override System.Windows.Media.Geometry? GetLayoutClip(Size layoutSlotSize) => null;
}
