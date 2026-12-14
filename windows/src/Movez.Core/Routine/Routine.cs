using Movez.Core.Library;

namespace Movez.Core.Routine;

/// <summary>One movement in a generated routine, with the seconds it is actually given.</summary>
public sealed record RoutineBlock(Movement Movement, int Seconds)
{
    public string Id => Movement.Id;

    public bool PerSide => Movement.PerSide;

    /// <summary>Seconds given to each side of a per-side movement.</summary>
    public int SecondsPerSide => PerSide ? Seconds / 2 : Seconds;
}

/// <summary>
/// A generated full break: a circulation warm-up, then balance, flexibility and strength in a random
/// order, then a closer to come back to the desk on.
/// </summary>
/// <remarks>
/// It has no name. The movements are drawn at random, so a title could only describe whichever
/// region the draw happened to land on, and naming by region put "Hip reset" over about a third of
/// all routines, because the hip region set is the broadest one in the library.
///
/// The type shares its name with its namespace, as the Swift file does with its folder; code
/// outside <c>Movez.Core.Routine</c> names it through an alias
/// (<c>using Routine = Movez.Core.Routine.Routine;</c> after the file's namespace line).
/// </remarks>
public sealed record Routine(Guid Id, ValueList<RoutineBlock> Blocks)
{
    /// <summary>
    /// Every movement runs for a minute, a per-side one thirty seconds a side. The library's own
    /// <c>block_seconds</c> varies from 20 to 90 s, and fitting a five-minute budget around it took a
    /// repair pass that quietly favoured long movements over short ones.
    /// </summary>
    public const int BlockSeconds = 60;

    /// <summary>
    /// The lead-in before each movement, the first included: a moment to read what is coming before
    /// the clock starts.
    /// </summary>
    public const int LeadInSeconds = 5;

    /// <summary>The buckets the last block is drawn from, as one pool.</summary>
    public static readonly IReadOnlySet<Bucket> Closers = new HashSet<Bucket> { Bucket.Hwf, Bucket.Eye, Bucket.Bre };

    /// <summary>Movement time plus a lead-in before every movement.</summary>
    public int TotalSeconds => MovementSeconds + LeadInSeconds * Blocks.Count;

    public int MovementSeconds => Blocks.Aggregate(0, (total, block) => total + block.Seconds);

    public IReadOnlyList<string> MovementIds => Blocks.Select(block => block.Movement.Id).ToList();

    public IReadOnlyList<Bucket> Buckets => Blocks.Select(block => block.Movement.Bucket).ToList();

    /// <summary>
    /// The regions worked by the strength block, carried into the next break so the same region is
    /// not loaded twice in a row.
    /// </summary>
    public IReadOnlySet<Region> StrengthRegions
    {
        get
        {
            var strength = Blocks.FirstOrDefault(block => block.Movement.Bucket == Bucket.Str);
            return strength is null ? new HashSet<Region>() : new HashSet<Region>(strength.Movement.Regions);
        }
    }
}

/// <summary>
/// A generated micro-break: one per-side movement for the whole minute, thirty seconds a side, or
/// two one-sided movements of thirty seconds each, each with a lead-in before it.
/// </summary>
public sealed record MicroBreak(Guid Id, ValueList<RoutineBlock> Blocks)
{
    /// <summary>
    /// Each block after a lead-in. The first movement gets one too: the count-in names it, but only
    /// the lead-in shows its instructions before its clock starts.
    /// </summary>
    public MicroTimeline Timeline =>
        new(new ValueList<int>(Blocks.Select(block => block.Seconds)), Routine.LeadInSeconds);

    /// <summary>65 s for one movement, 70 s for two.</summary>
    public int TotalSeconds => Timeline.TotalSeconds;

    public IReadOnlyList<string> MovementIds => Blocks.Select(block => block.Movement.Id).ToList();

    /// <summary>Seconds into the running micro-break at which each block's movement starts.</summary>
    public int StartsAt(int block) => Timeline.StartsAt(block);

    /// <summary>The blocks the user got at least halfway through in <paramref name="seconds"/> of running time.</summary>
    public IReadOnlyList<RoutineBlock> BlocksRun(int seconds) =>
        Timeline.IndicesRun(seconds).Select(index => Blocks[index]).ToList();
}
