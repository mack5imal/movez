using System.Globalization;
using Movez.Core.Library;
using Movez.Core.Signals;

namespace Movez.Core.UI.Settings;

/// <summary>One line of the state inspector.</summary>
public sealed record InspectorRow(string Label, string Value)
{
    public string Id => Label;

    /// <summary>"state            sitting": padded so the values line up in a monospaced block.</summary>
    public string Rendered(int labelWidth) =>
        Label + new string(' ', Math.Max(1, labelWidth - Label.Length)) + Value;
}

/// <summary>Everything the debug section draws, as plain values.</summary>
public sealed record DebugState
{
    /// <summary>The three speeds the debug section offers.</summary>
    public static readonly IReadOnlyList<double> TimeScales = [1, 10, 60];

    public static readonly IReadOnlyList<(double Value, string Label)> TimeScaleOptions =
        TimeScales.Select(scale => (scale, string.Create(CultureInfo.InvariantCulture, $"{(int)scale}×"))).ToList();

    public const string TransitionsHeading = "transitions (newest first)";

    public double TimeScale { get; set; } = 1;

    public ValueList<InspectorRow> Rows { get; set; } = new([]);

    /// <summary>Newest first, already formatted, capped at the log's twenty.</summary>
    public ValueList<string> Transitions { get; set; } = new([]);

    /// <summary>The width the labels are padded to, so every value starts in the same column.</summary>
    public int LabelWidth => (Rows.Count == 0 ? 0 : Rows.Max(row => row.Label.Length)) + 2;

    /// <summary>The whole inspector as one block of text: what the view draws and the tests read.</summary>
    public string InspectorText
    {
        get
        {
            var width = LabelWidth;
            var fields = string.Join("\n", Rows.Select(row => row.Rendered(width)));
            return Transitions.Count == 0
                ? fields
                : $"{fields}\n\n{TransitionsHeading}\n{string.Join("\n", Transitions)}";
        }
    }

    /// <summary>The signal injectors, in the order the section lays them out.</summary>
    public static IReadOnlyList<SignalInjector> SignalInjectors =>
        SignalInjectorExtensions.AllCases.Where(injector => !injector.IsSchedulerAction()).ToList();

    public static IReadOnlyList<SignalInjector> SchedulerActions =>
        SignalInjectorExtensions.AllCases.Where(injector => injector.IsSchedulerAction()).ToList();
}

/// <summary>What the debug section can ask the app to do.</summary>
public sealed class DebugActions
{
    public Action<double> SetTimeScale { get; set; } = _ => { };

    public Action<SignalInjector> Fire { get; set; } = _ => { };
}
