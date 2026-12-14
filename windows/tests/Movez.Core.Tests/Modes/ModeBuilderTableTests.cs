using System.Globalization;
using Movez.Core.History;
using Movez.Core.Library;
using Movez.Core.Modes;
using Movez.Core.Routine;
using Movez.Core.Scheduler;
using Movez.Core.Settings;
using Movez.Core.Strength;
using Movez.Core.Tests.Library;
using Movez.Core.Tests.Routine;
using Movez.Core.Tests.Scheduler;

namespace Movez.Core.Tests.Modes;

/// <summary>
/// The mode table hands out builders that build exactly what the builders themselves build: going
/// through <see cref="ModeBuilderTable.Standard"/> adds lookup and context assembly, never a
/// different pick. Not a port of a Swift test; it holds the Windows table to the builders the
/// golden fixtures already pin.
/// </summary>
public sealed class ModeBuilderTableTests
{
    private static ModeBuilderTable Table => ModeBuilderTable.Standard(TestLibraries.BundledStrength, TestLibraries.BundledMovement);

    /// <summary>
    /// The first context of each of the golden fixture's first twenty full-break configurations, built
    /// once through the table and once by <see cref="RoutineBuilder"/> directly.
    /// </summary>
    [Fact]
    public void testTheStandardTableBuildsTheGoldenMovementContextsAsTheRoutineBuilderDoes()
    {
        var library = TestLibraries.BundledMovement;
        var contexts = new GoldenContexts(library).FullContexts()
            .Where((_, index) => index % GoldenContexts.FullSeedCount == 0)
            .Take(20)
            .ToList();
        Assert.Equal(20, contexts.Count);

        foreach (var (label, context) in contexts)
        {
            var coordinator = new FakeModeCoordinator(library) { ContextOverride = context };
            var planned = Table.Builder(BreakMode.Movement.RawValue()).FullBreak(coordinator, SchedulerHarness.MondayMorning);
            var direct = new RoutineBuilder(library).Build(context);

            // A routine's id is a fresh UUID on the Mac too, so only its picks and lengths compare.
            Assert.True(direct.MovementIds.SequenceEqual(planned.MovementIds), label);
            Assert.True(direct.Blocks.Select(block => block.Seconds).SequenceEqual(planned.Parts.Select(part => part.Seconds)), label);
            Assert.Equal(BreakKind.Movement, planned.Kind);
        }
    }

    /// <summary>
    /// Twenty Strength contexts, varying the day's seed, the equipment, the wall, the focus and how
    /// many of the day's strength breaks are already done, built once through the table and once
    /// by the planner and <see cref="StrengthBreakBuilder"/> directly.
    /// </summary>
    [Fact]
    public void testTheStandardTableBuildsStrengthContextsAsTheStrengthBuilderDoes()
    {
        var movementLibrary = TestLibraries.BundledMovement;
        var strengthLibrary = TestLibraries.BundledStrength;
        var now = SchedulerHarness.MondayMorning;
        StrengthEquipment[][] kits =
        [
            [], [StrengthEquipment.Dumbbells], [StrengthEquipment.Kettlebell],
            [StrengthEquipment.Dumbbells, StrengthEquipment.Kettlebell],
        ];
        var focuses = StrengthFocusExtensions.AllCases;

        for (var index = 0; index < 20; index++)
        {
            var coordinator = new FakeModeCoordinator(movementLibrary)
            {
                SchedulerDayKey = DayKey.Key(now.AddDays(index)),
            };
            var settings = coordinator.Settings;
            settings.StrengthEquipment = new HashSet<StrengthEquipment>(kits[index % kits.Length]);
            settings.StrengthSolidWallNearby = index % 2 == 0;
            settings.StrengthFocus = focuses[index % focuses.Count];
            settings.StrengthDifficultyCap = 1 + index % 3;
            var doneToday = index % 3;
            for (var done = 0; done < doneToday; done++)
            {
                coordinator.History.Record(new BreakRecord(
                    now.AddMinutes(-60 * (doneToday - done)), BreakRecord.MovementBreakName, BreakResult.Done, 5, 5, BreakKind.StrengthA));
            }

            var planned = Table.Builder(BreakMode.Strength.RawValue()).FullBreak(coordinator, now);

            var plan = new StrengthDayPlanner(TimeZoneInfo.Local).Next(
                coordinator.History.BreakRecords,
                settings.StrengthBreaksPerDay,
                settings.StrengthFocus,
                StrengthDayPlanner.ArmBreakPossible(settings.StrengthEquipment),
                now);
            var strength = Assert.IsType<NextFullBreak.Strength>(plan);
            var context = new StrengthContext
            {
                Equipment = settings.StrengthEquipment,
                SolidWallNearby = settings.StrengthSolidWallNearby,
                DifficultyCap = settings.StrengthDifficultyCap,
                Focus = settings.StrengthFocus,
                Seed = SplitMix64.Seed(coordinator.SchedulerDayKey, doneToday),
            };
            var direct = new StrengthBreakBuilder(strengthLibrary).Build(strength.Letter, strength.SetOrder, context);

            var label = string.Create(CultureInfo.InvariantCulture, $"context {index}");
            Assert.True(direct.MovementIds.SequenceEqual(planned.MovementIds), label);
            Assert.Equal(direct.Id, planned.Id);
            Assert.Equal(direct.Letter.BreakKind(), planned.Kind);
        }
    }

    /// <summary>A mode whose library did not load is served by the fallback mode's builder.</summary>
    [Fact]
    public void testATableWithoutTheStrengthLibraryServesStrengthWithTheMovementBuilder()
    {
        var table = ModeBuilderTable.Standard(null, TestLibraries.BundledMovement);
        Assert.IsType<MovementModeBuilder>(table.Builder(BreakMode.Strength.RawValue()));
        Assert.IsType<StrengthModeBuilder>(Table.Builder(BreakMode.Strength.RawValue()));
    }
}
