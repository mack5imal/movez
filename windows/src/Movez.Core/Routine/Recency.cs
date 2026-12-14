namespace Movez.Core.Routine;

/// <summary>How recently a movement has been served, expressed as a weight multiplier.</summary>
/// <remarks>
/// The chaining rules only ever looked at the day in front of them, so yesterday's movements were
/// exactly as likely as any other and the same few came round again and again. A movement served
/// in the last three days is therefore weighted down, most for yesterday, and is back to full
/// weight on the fourth day.
///
/// Distance is measured in whole calendar days rather than elapsed seconds on purpose: the menu
/// caches the routine it advertises, so a weight that drifted through the day would let the
/// overlay serve something other than what the menu promised.
/// </remarks>
public static class Recency
{
    /// <summary>How far back a serving is remembered.</summary>
    public const int HorizonDays = 3;

    /// <summary>
    /// How hard the accumulated score bites in Movement mode. One serving yesterday leaves a
    /// sixth of the weight. It was 2, a third, until a stronger penalty was asked for to space
    /// repeats out (DECISIONS 89): a simulation of the owner's days put it at a movement served
    /// yesterday coming back 5% of the time rather than 8%, while the draw stays unpredictable.
    /// </summary>
    public const double MovementPenalty = 5.0;

    /// <summary>
    /// Strength mode's penalty, left at 2 when Movement mode's rose. <c>scripts/simulate_strength.py</c>
    /// mirrors it, as the Swift constant does, so all of them change together.
    /// </summary>
    public const double StrengthModePenalty = 2.0;

    /// <summary>How much one serving that many days ago counts for.</summary>
    public static double Weight(int daysAgo)
    {
        if (daysAgo < 1 || daysAgo > HorizonDays)
        {
            return 0;
        }
        return (double)(HorizonDays - daysAgo + 1) / HorizonDays;
    }

    /// <summary>
    /// The multiplier for a movement with the given score under a mode's penalty. Never zero: a
    /// small pool that has all been served recently still has to produce a routine.
    /// </summary>
    public static double Multiplier(double score, double penalty) => 1 / (1 + penalty * Math.Max(0, score));
}
