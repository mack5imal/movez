using System.Text.RegularExpressions;
using Movez.Core.History;
using Movez.Core.Library;
using Movez.Core.Modes;
using Movez.Core.Routine;
using Movez.Core.Strength;
using Movez.Core.Tests.Library;
using Movez.Core.Tests.Routine;
using Movez.Core.Tests.Scheduler;

namespace Movez.Core.Tests.Modes;

using Routine = Movez.Core.Routine.Routine;

/// <summary>S24: a third mode is a new definition, not new branches through the code that serves two.</summary>
public sealed partial class ModeExtensibilityTests
{
    /// <summary>A mode that exists only in the test target, with its own badge and library.</summary>
    private static readonly ModeDefinition Hundreds = new()
    {
        Id = "hundreds",
        DisplayName = "100s",
        EyebrowWord = "100s",
        BadgeGlyph = "mode.hundreds",
        MenuBarGlyph = "mode.hundreds",
        SettingsGroup = new ModeSettingsGroup("hundreds", "100S"),
        IsSetUp = null,
    };

    [Fact]
    public void testEveryRealModeHasADefinitionInTheStandardTable()
    {
        Assert.Equal(BreakModeExtensions.AllCases.Select(mode => mode.RawValue()), ModeDefinitionTable.Standard.Ids);
        foreach (var mode in BreakModeExtensions.AllCases)
        {
            Assert.Equal(mode.RawValue(), mode.Definition().Id);
        }
        Assert.Equal("MOVEMENT BREAK", BreakMode.Movement.Definition().BreakEyebrow);
        Assert.Equal("STRENGTH MICRO-BREAK", BreakMode.Strength.Definition().MicroBreakEyebrow);
        Assert.Null(BreakMode.Movement.Definition().IsSetUp);
        Assert.NotNull(BreakMode.Strength.Definition().IsSetUp);
    }

    [Fact]
    public void testAThirdDefinitionIsLookedUpAndListedWithoutProductionChanges()
    {
        var table = new ModeDefinitionTable([.. ModeDefinitionTable.Standard.Definitions, Hundreds]);

        Assert.Equal(Hundreds, table.Definition("hundreds"));
        Assert.Equal(["movement", "strength", "hundreds"], table.Ids);
        Assert.Equal(["Movement", "Strength", "100s"], table.Definitions.Select(definition => definition.DisplayName));
        Assert.Equal("100s BREAK", table.Definition("hundreds")?.BreakEyebrow);
        Assert.Equal(ModeDefinition.Movement, table.Definition("movement"));
        Assert.Null(ModeDefinitionTable.Standard.Definition("hundreds"));
    }

    /// <summary>
    /// Swift's <c>AppCoordinator.plannedBreak(modeId:at:)</c>: the coordinator's one build path,
    /// the mode's builder looked up in its table. The Swift test drives it through
    /// <c>CoordinatorHarness</c>; until the coordinator is ported, <see cref="FakeModeCoordinator"/>
    /// stands in for it.
    /// </summary>
    private static PlannedBreak PlannedBreak(ModeBuilderTable table, IModeBuildingCoordinator coordinator, string modeId, DateTimeOffset now) =>
        table.Builder(modeId).FullBreak(coordinator, now);

    [Fact]
    public void testAThirdModeBuildsABreakThroughTheCoordinatorsBuildPath()
    {
        var fixture = RoutineTestSupport.Library.Movements.Where(movement => movement.Bucket == Bucket.Str).Take(3).ToList();
        var table = ModeBuilderTable
            .Standard(TestLibraries.BundledStrength, RoutineTestSupport.Library)
            .Adding(new HundredsBuilder(fixture), Hundreds.Id);
        var coordinator = new FakeModeCoordinator(RoutineTestSupport.Library);
        var now = SchedulerHarness.MondayMorning;

        var planned = PlannedBreak(table, coordinator, Hundreds.Id, now);
        Assert.Equal(fixture.Select(movement => movement.Id), planned.MovementIds);
        Assert.Equal([100, 100, 100], planned.Parts.Select(part => part.Seconds));
        Assert.Equal(3 * (100 + Routine.LeadInSeconds), planned.PlannedSeconds);
        Assert.Equal(planned, PlannedBreak(table, coordinator, Hundreds.Id, now));

        // The two real modes come out of the same path, and a mode with no builder is served by
        // the fallback mode's rather than not at all.
        Assert.Equal(BreakKind.Movement, PlannedBreak(table, coordinator, BreakMode.Movement.RawValue(), now).Kind);
        Assert.Equal(BreakKind.StrengthA, PlannedBreak(table, coordinator, BreakMode.Strength.RawValue(), now).Kind);
        Assert.NotNull(PlannedBreak(table, coordinator, "unknown", now).Routine);
    }

    /// <summary>
    /// Every C# spelling of a branch on a mode case: a <c>case</c> or <c>is</c> pattern, a
    /// comparison, a switch-expression arm and a conditional on a qualified <c>Strength</c> or
    /// <c>Movement</c> case. A qualifier starts with a capital, as a type does, so comparing two
    /// movements (<c>a == block.Movement</c>) is not taken for one.
    /// </summary>
    [GeneratedRegex(
        @"\b(?:case|is)\s+(?:not\s+)?(?:[A-Z]\w*\.)+(?:Strength|Movement)\b"
        + @"|[!=]=\s*(?:[A-Z]\w*\.)+(?:Strength|Movement)\b"
        + @"|(?:[A-Z]\w*\.)+(?:Strength|Movement)\b(?:\s+\w+)?\s*=>"
        + @"|(?:[A-Z]\w*\.)+Movement \?(?![?.])",
        RegexOptions.CultureInvariant)]
    private static partial Regex ModeBranch();

    /// <summary>
    /// Code that tells the modes apart lives only in <c>windows/src/Movez.Core/Modes/</c>
    /// (DECISIONS 54), the same rule the Mac app holds <c>Sources/movez/Modes/</c> to. This greps
    /// every C# source under <c>windows/src/</c> for a branch on a mode case.
    /// </summary>
    /// <remarks>
    /// The one allowed exception is <c>StrengthModeBuilder</c>, which matches the strength
    /// planner's own <c>NextFullBreak.Strength</c> plan. That is a branch inside one mode, not
    /// between modes. Build output under <c>bin/</c> and <c>obj/</c> is not source.
    /// </remarks>
    [Fact]
    public void testModeBranchingLivesOnlyInTheModesFolder()
    {
        var sources = Path.Combine(RoutineTestSupport.RepoRoot, "windows", "src");
        var modes = Path.GetFullPath(Path.Combine(sources, "Movez.Core", "Modes")) + Path.DirectorySeparatorChar;
        var allowed = new HashSet<string>(StringComparer.Ordinal) { "StrengthModeBuilder.cs" };
        Assert.True(Directory.Exists(sources), sources);

        var offenders = new List<string>();
        foreach (var path in Directory.EnumerateFiles(sources, "*.cs", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        {
            var full = Path.GetFullPath(path);
            var segments = Path.GetRelativePath(sources, full).Split(Path.DirectorySeparatorChar);
            if (full.StartsWith(modes, StringComparison.Ordinal)
                || allowed.Contains(Path.GetFileName(full))
                || segments.Contains("bin") || segments.Contains("obj"))
            {
                continue;
            }
            var text = File.ReadAllText(full);
            if (ModeBranch().IsMatch(text))
            {
                offenders.Add(Path.GetRelativePath(sources, full));
            }
        }
        Assert.True(offenders.Count == 0,
            $"only windows/src/Movez.Core/Modes/ may branch on a mode; offenders: {string.Join(", ", offenders)}");
    }

    /// <summary>
    /// The pattern itself has to catch the spellings it claims to, or the check above passes for
    /// the wrong reason.
    /// </summary>
    [Fact]
    public void testTheModeBranchPatternCatchesEverySpelling()
    {
        string[] spellings =
        [
            "case BreakMode.Strength:", "case PlannedBreak.Strength x:", "case BreakMode.Movement:",
            "case PlannedBreak.Movement m:", "if (mode == BreakMode.Strength) {", "if (mode != BreakMode.Movement) {",
            "mode == BreakMode.Movement ? a : b", "if (planned is PlannedBreak.Strength s) {",
            "if (planned is not PlannedMicro.Movement) {", "BreakMode.Strength => 1,",
            "PlannedMicro.Movement movement => movement.Micro,",
        ];
        foreach (var spelling in spellings)
        {
            Assert.True(ModeBranch().IsMatch(spelling), spelling);
        }
        string[] innocent = ["case BreakKind.StrengthA:", "new PlannedBreak.Strength(strengthBreak)", "if (a.Movement == block.Movement) {"];
        foreach (var spelling in innocent)
        {
            Assert.False(ModeBranch().IsMatch(spelling),
                $"{spelling}: a longer case name that merely starts with a mode's, or a value that is not a mode, is not a mode branch");
        }
    }
}

/// <summary>
/// The test-only mode's builder: a hundred seconds on each movement of a fixture library of its
/// own. It is nothing the app ships, which is the point: it reaches the coordinator through the
/// builder table alone.
/// </summary>
internal sealed class HundredsBuilder(IReadOnlyList<Movement> fixture) : IModeBreakBuilding
{
    public IReadOnlyList<string> PreviewKeyParts(IModeBuildingCoordinator coordinator, DateTimeOffset now) => ["hundreds"];

    public PlannedBreak FullBreak(IModeBuildingCoordinator coordinator, DateTimeOffset now)
    {
        var seed = SplitMix64.Seed(coordinator.SchedulerDayKey, coordinator.BreakIndexToday(now));
        var blocks = fixture.Select(movement => new RoutineBlock(movement, 100));
        return new PlannedBreak.Movement(new Routine(SeededGuid.Seeded(seed, 100), new ValueList<RoutineBlock>(blocks)));
    }

    public PlannedMicro MicroBreak(IModeBuildingCoordinator coordinator, DateTimeOffset now, IReadOnlySet<string> nextFullBreakIds) =>
        new PlannedMicro.Movement(new MicroBreak(
            SeededGuid.Seeded(0, 101),
            new ValueList<RoutineBlock>(fixture.Take(1).Select(movement => new RoutineBlock(movement, 60)))));

    public ModeDayProgress? DayProgress(IModeBuildingCoordinator coordinator, DateTimeOffset now) => null;
}
