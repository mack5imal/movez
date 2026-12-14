using System.Globalization;
using Movez.Core.Scheduler;
using Movez.Core.Strength;

namespace Movez.Core.Modes;

/// <summary>The dropdown's words for a mode that plans its day.</summary>
/// <remarks>
/// They live in <c>Modes/</c> beside <see cref="ModeDayProgress"/> so the menu never asks which
/// mode it is showing: a mode with a day plan hands the menu its progress, and these strings are
/// all the menu reads from it. A mode without one (Movement) has no progress, so its header keeps
/// no subtitle and its away state keeps its own sentence.
/// </remarks>
public static class ModeMenuCopy
{
    /// <summary>
    /// "Strength · A day · break 2 of 3", or "Strength · end-range break" once the day's strength
    /// breaks are done and every full break left today is an end-range one.
    /// </summary>
    public static string MenuSubtitle(this ModeDayProgress progress) =>
        progress.BreakNumber is not { } breakNumber
            ? "Strength · end-range break"
            : string.Create(CultureInfo.InvariantCulture,
                $"Strength · {progress.DayLetter.RawValue()} day · break {breakNumber} of {progress.BreaksPerDay}");

    /// <summary>
    /// The away subtitle, which says what the user's away setting is doing to the countdown and that
    /// the absence did not use up a strength break: away time is never a break, and never described
    /// as rest.
    /// </summary>
    /// <remarks>
    /// After the day's strength breaks the second sentence is left off. The design only words the
    /// strength case, and the header already names the end-range break once the user is back.
    /// </remarks>
    public static string AwaySubtitle(this ModeDayProgress progress, AwayBehaviour behaviour, int minutesLeft) =>
        (behaviour, progress.BreakNumber) switch
        {
            (AwayBehaviour.Reset, { } number) => string.Create(CultureInfo.InvariantCulture,
                $"Timer restarts when you’re back. Strength break {number} of {progress.BreaksPerDay} is still next."),
            (AwayBehaviour.Pause, { } number) => string.Create(CultureInfo.InvariantCulture,
                $"Countdown paused with {minutesLeft} min left. Strength break {number} of {progress.BreaksPerDay} is still next."),
            (AwayBehaviour.Reset, null) => "Timer restarts when you’re back.",
            (AwayBehaviour.Pause, null) => string.Create(CultureInfo.InvariantCulture,
                $"Countdown paused with {minutesLeft} min left."),
            _ => throw new ArgumentOutOfRangeException(nameof(behaviour), behaviour, null),
        };
}
