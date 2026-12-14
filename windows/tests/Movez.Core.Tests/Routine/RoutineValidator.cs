using Movez.Core.Library;
using Movez.Core.Routine;

namespace Movez.Core.Tests.Routine;

using Routine = Movez.Core.Routine.Routine;

/// <summary>
/// Checks a routine against the rules every generated break must meet. An empty result means the
/// routine is valid.
/// </summary>
/// <remarks>
/// The strict contract: five blocks, a circulation warm-up first, balance, flexibility and strength
/// in any order, then a hand, eye or breathing closer, each block exactly a minute.
/// <c>allowSampleShapes</c> relaxes all of that to "opens on circulation, three to six blocks of 20
/// to 90 s" for the worked examples R1–R9 in the library document, which predate these rules.
///
/// It lives in the test project: the builders keep to the shape by construction, and only the tests
/// check that they do.
/// </remarks>
internal static class RoutineValidator
{
    public const int BlockCount = 5;

    public static List<string> Validate(
        Routine routine,
        MovementLibrary library,
        IReadOnlySet<string>? excluded = null,
        bool allowSampleShapes = false)
    {
        var problems = new List<string>();
        problems.AddRange(BlockCountProblems(routine, allowSampleShapes));
        problems.AddRange(OrderProblems(routine, allowSampleShapes));
        problems.AddRange(DurationProblems(routine, allowSampleShapes));
        problems.AddRange(MembershipProblems(routine, library, excluded ?? new HashSet<string>()));
        return problems;
    }

    private static List<string> BlockCountProblems(Routine routine, bool allowSampleShapes)
    {
        var count = routine.Blocks.Count;
        if (allowSampleShapes)
        {
            return count < 3 || count > 6 ? [$"block count {count} is outside 3…6"] : [];
        }
        return count != BlockCount ? [$"block count {count} is not {BlockCount}"] : [];
    }

    private static List<string> OrderProblems(Routine routine, bool allowSampleShapes)
    {
        var buckets = routine.Buckets;
        var problems = new List<string>();
        if (buckets.Count == 0 || buckets[0] != Bucket.Cir)
        {
            problems.Add("first block is not a circulation movement");
        }
        if (allowSampleShapes || buckets.Count != BlockCount)
        {
            return problems;
        }

        var working = buckets.Skip(1).Take(3).ToList();
        var workingSet = new HashSet<Bucket>(working);
        if (!workingSet.SetEquals(RoutineBuilder.WorkingBuckets) || working.Count != workingSet.Count)
        {
            var found = string.Join(", ", working.Select(bucket => bucket.RawValue()));
            problems.Add($"blocks 2–4 are {found}, expected one each of BAL, FLX and STR");
        }
        var last = buckets[^1];
        if (!Routine.Closers.Contains(last))
        {
            problems.Add($"block 5 is {last.RawValue()}, expected HWF, EYE or BRE");
        }
        return problems;
    }

    private static List<string> DurationProblems(Routine routine, bool allowSampleShapes) =>
        routine.Blocks.Select(block =>
        {
            if (allowSampleShapes)
            {
                return block.Seconds < 20 || block.Seconds > 90
                    ? $"{block.Movement.Id} runs {block.Seconds} s, outside the 20…90 s sample range"
                    : null;
            }
            return block.Seconds != Routine.BlockSeconds
                ? $"{block.Movement.Id} runs {block.Seconds} s, not {Routine.BlockSeconds} s"
                : null;
        }).OfType<string>().ToList();

    private static List<string> MembershipProblems(Routine routine, MovementLibrary library, IReadOnlySet<string> excluded)
    {
        var problems = new List<string>();
        var seen = new HashSet<string>();
        foreach (var block in routine.Blocks)
        {
            var id = block.Movement.Id;
            if (library.Movement(id) is null)
            {
                problems.Add($"{id} is not in the library");
            }
            if (excluded.Contains(id))
            {
                problems.Add($"{id} is excluded but was served");
            }
            if (!seen.Add(id))
            {
                problems.Add($"{id} appears twice in one routine");
            }
        }
        return problems;
    }
}
