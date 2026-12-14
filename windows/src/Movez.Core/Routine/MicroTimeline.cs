using Movez.Core.Library;

namespace Movez.Core.Routine;

/// <summary>
/// How every micro-break runs, whichever library built it: each block appears after the earlier
/// blocks' lead-ins and seconds, and starts moving one lead-in later.
/// </summary>
/// <remarks>
/// The one place that rule is written. The micro-break types, the panel that runs them and the
/// record of what was done all read it from here, each with its own library's lead-in, so a lead-in
/// tuned for one mode moves the panel and the record together.
/// </remarks>
public sealed record MicroTimeline(ValueList<int> BlockSeconds, int LeadInSeconds)
{
    /// <summary>Every block after its lead-in: 65 s for one movement, 70 s for two.</summary>
    public int TotalSeconds => BlockSeconds.Aggregate(0, (total, seconds) => total + LeadInSeconds + seconds);

    /// <summary>Seconds into the running micro-break at which a block appears; its lead-in starts there.</summary>
    public int AppearsAt(int block) =>
        BlockSeconds.Take(block).Aggregate(0, (total, seconds) => total + LeadInSeconds + seconds);

    /// <summary>Seconds into the running micro-break at which a block's movement starts.</summary>
    public int StartsAt(int block) => AppearsAt(block) + LeadInSeconds;

    /// <summary>
    /// The blocks the user got at least halfway through in <paramref name="seconds"/> of running
    /// time, by index: the rule a full break is held to, applied to each movement.
    /// </summary>
    public IReadOnlyList<int> IndicesRun(int seconds) =>
        Enumerable.Range(0, BlockSeconds.Count)
            .Where(index => (seconds - StartsAt(index)) * 2 >= BlockSeconds[index])
            .ToList();
}
