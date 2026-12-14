using System.Globalization;
using Movez.Core.Library;
using Movez.Core.Routine;
using Movez.Core.Tests.Library;

namespace Movez.Core.Tests.Routine;

using Routine = Movez.Core.Routine.Routine;

/// <summary>Shared fixtures and the simulated-day driver used by the routine tests.</summary>
internal static class RoutineTestSupport
{
    public static MovementLibrary Library => TestLibraries.BundledMovement;

    private static readonly Lazy<RoutineBuilder> LazyBuilder = new(() => new RoutineBuilder(Library));
    private static readonly Lazy<MicroBreakBuilder> LazyMicroBuilder = new(() => new MicroBreakBuilder(Library));

    public static RoutineBuilder Builder => LazyBuilder.Value;

    public static MicroBreakBuilder MicroBuilder => LazyMicroBuilder.Value;

    public sealed class DayOptions
    {
        public int Breaks { get; set; } = 8;
        public Focus Focus { get; set; } = Focus.None;
        public IReadOnlySet<Equipment> Equipment { get; set; } = new HashSet<Equipment>();
        public IReadOnlySet<Requirement> Unavailable { get; set; } = new HashSet<Requirement>();
        public IReadOnlySet<string> Excluded { get; set; } = new HashSet<string>();
        public int DifficultyCap { get; set; } = 2;
        public IReadOnlySet<string> UnlockedDiff3 { get; set; } = new HashSet<string>();

        /// <summary>How recently each movement was served, as the coordinator reads it out of history.</summary>
        public IReadOnlyDictionary<string, double> Recency { get; set; } = new Dictionary<string, double>();
    }

    /// <summary>Runs a day of breaks the way the coordinator will, threading the day's history forward.</summary>
    public static List<Routine> SimulateDay(ulong seed, DayOptions? options = null)
    {
        options ??= new DayOptions();
        var used = new HashSet<string>();
        IReadOnlySet<Region> lastStrengthRegions = new HashSet<Region>();
        var routines = new List<Routine>();

        for (var index = 0; index < options.Breaks; index++)
        {
            var context = new RoutineContext
            {
                UsedMovementIdsToday = new HashSet<string>(used),
                UsedStrRegionsLastBreak = lastStrengthRegions,
                Equipment = options.Equipment,
                Unavailable = options.Unavailable,
                Excluded = options.Excluded,
                Focus = options.Focus,
                DifficultyCap = options.DifficultyCap,
                UnlockedDiff3 = options.UnlockedDiff3,
                Recency = options.Recency,
                // Swift's `seed &+ UInt64(index &* 7919)`: wrapping, in 64 bits.
                Seed = unchecked(seed + (ulong)(index * 7919)),
            };

            var routine = Builder.Build(context);
            routines.Add(routine);

            used.UnionWith(routine.MovementIds);
            lastStrengthRegions = routine.StrengthRegions;
        }
        return routines;
    }

    /// <summary>A single routine with everything else left at its default.</summary>
    public static Routine Routine(ulong seed, Action<RoutineContext>? configure = null)
    {
        var context = new RoutineContext { Seed = seed };
        configure?.Invoke(context);
        return Builder.Build(context);
    }

    /// <summary>
    /// The repository root, found by walking up from the test assembly to the folder that holds the
    /// movement library, so the tests read the shared fixtures from where the Mac app keeps them.
    /// </summary>
    public static string RepoRoot
    {
        get
        {
            var directory = new DirectoryInfo(AppContext.BaseDirectory);
            while (directory is not null)
            {
                if (File.Exists(Path.Combine(directory.FullName, "movement-library-v4.json"))
                    && Directory.Exists(Path.Combine(directory.FullName, "Tests", "movezTests")))
                {
                    return directory.FullName;
                }
                directory = directory.Parent;
            }
            throw new InvalidOperationException($"no repository root above {AppContext.BaseDirectory}");
        }
    }

    /// <summary>
    /// Where the tests drop transcript evidence: <c>build/windows/</c> under the repository root, next
    /// to the Mac tests' <c>build/</c> files but apart from them, so neither app overwrites the other's.
    /// </summary>
    public static string EvidencePath(string name)
    {
        var directory = Path.Combine(RepoRoot, "build", "windows");
        Directory.CreateDirectory(directory);
        return Path.Combine(directory, name);
    }

    public static void Write(string text, string name)
    {
        try
        {
            File.WriteAllText(EvidencePath(name), text);
        }
        catch (IOException)
        {
            // Swift's `try?`: evidence is a convenience, never a reason for a test to fail.
        }
    }

    public static string Describe(Routine routine)
    {
        var lines = new List<string>
        {
            $"{string.Join(" → ", routine.Buckets.Select(bucket => bucket.RawValue()))}  [{routine.TotalSeconds.ToString(CultureInfo.InvariantCulture)} s total]",
        };
        foreach (var block in routine.Blocks)
        {
            lines.Add($"    {block.Movement.Id.Padded(8)}{block.Movement.Name.Padded(42)}{block.Seconds.ToString(CultureInfo.InvariantCulture)} s");
        }
        return string.Join("\n", lines);
    }

    /// <summary>Swift's <c>String.padded(to:)</c>: at least one space after the text.</summary>
    public static string Padded(this string text, int width) =>
        text.Length >= width ? text + " " : text + new string(' ', width - text.Length);
}
