using System.Text;

namespace Movez.Core.Routine;

/// <summary>SplitMix64 — a tiny, stable PRNG.</summary>
/// <remarks>
/// The coordinator seeds the builder with <c>hash(day, breakIndex)</c>, where the index is the
/// day's recorded breaks, so a relaunch mid-day builds the next break from the same seed it would
/// have had. The routine is the same only when the rest of its context is too: the movements of a
/// break put on screen but not done are remembered as served only until the app quits. A stable
/// seed requires a generator whose output does not depend on the runtime's version, which
/// <see cref="Random"/> does not promise, and the Windows app must draw exactly the numbers the
/// Mac app draws, so this is a line-for-line port of the Swift generator.
///
/// It is a mutable struct, as Swift's is: copying it copies the state, and the builders pass it by
/// <c>ref</c> where Swift passes it <c>inout</c>. All arithmetic is unsigned 64-bit and wraps, as
/// Swift's <c>&amp;+</c> and <c>&amp;*</c> do.
/// </remarks>
public struct SplitMix64
{
    private ulong state;

    public SplitMix64(ulong seed)
    {
        state = seed;
    }

    public ulong Next()
    {
        unchecked
        {
            state += 0x9E37_79B9_7F4A_7C15UL;
            var result = state;
            result = (result ^ (result >> 30)) * 0xBF58_476D_1CE4_E5B9UL;
            result = (result ^ (result >> 27)) * 0x94D0_49BB_1331_11EBUL;
            return result ^ (result >> 31);
        }
    }

    /// <summary>A number in <c>0..&lt;1</c>, from the top 53 bits — the ones the generator mixes best.</summary>
    public double UnitInterval() => (Next() >> 11) * (1.0 / 9_007_199_254_740_992.0);

    /// <summary>An index drawn in proportion to <paramref name="weights"/>, or null when there is nothing to draw from.</summary>
    /// <remarks>
    /// Selection weights are fractional now that recency divides them, so the draw works in
    /// <c>double</c> rather than counting integer tickets. The weights are summed left to right, as
    /// Swift's <c>reduce(0, +)</c> sums them, so the total is the same double to the last bit.
    /// </remarks>
    public int? WeightedIndex(IReadOnlyList<double> weights)
    {
        var total = 0.0;
        foreach (var weight in weights)
        {
            total += weight;
        }
        if (!(total > 0))
        {
            return null;
        }
        var ticket = UnitInterval() * total;
        for (var index = 0; index < weights.Count; index++)
        {
            ticket -= weights[index];
            if (ticket < 0)
            {
                return index;
            }
        }
        return weights.Count - 1;
    }

    /// <summary>
    /// <paramref name="elements"/> in a random order. Fisher–Yates by hand, as the Swift app does it
    /// rather than trusting a library shuffle, so the order is as stable across releases, and across
    /// the two apps, as the generator itself.
    /// </summary>
    public List<T> Shuffled<T>(IEnumerable<T> elements)
    {
        var result = elements.ToList();
        if (result.Count <= 1)
        {
            return result;
        }
        for (var index = result.Count - 1; index > 0; index--)
        {
            var other = (int)(Next() % (ulong)(index + 1));
            (result[index], result[other]) = (result[other], result[index]);
        }
        return result;
    }

    /// <summary>
    /// A stable seed for a given day and break index: FNV-1a over the day key's UTF-8 bytes, then
    /// the index's two's-complement bits. A string's own hash code is not stable across launches,
    /// so the bytes are folded by hand.
    /// </summary>
    public static ulong Seed(string day, long index)
    {
        unchecked
        {
            var hash = 0xCBF2_9CE4_8422_2325UL;
            foreach (var value in Encoding.UTF8.GetBytes(day))
            {
                hash = (hash ^ value) * 0x0000_0100_0000_01B3UL;
            }
            hash = (hash ^ (ulong)index) * 0x0000_0100_0000_01B3UL;
            return hash;
        }
    }
}
