using Movez.Core.Library;
using Movez.Core.Routine;

namespace Movez.Core.Tests.Routine;

using Routine = Movez.Core.Routine.Routine;

/// <summary>
/// The nine worked routines R1–R9 in the library document are the design's reference shapes. They
/// predate the five-block rule — two of them run to six blocks, and their blocks run 45 to 90 s — so
/// the strict validator is not their contract. <c>allowSampleShapes</c> is.
/// </summary>
public sealed class RoutineFixturesTests
{
    private static MovementLibrary Library => RoutineTestSupport.Library;

    private static Routine RoutineFrom(RoutineTemplate template)
    {
        var blocks = template.Blocks
            .Select(block => Library.Movement(block.MovementId) is { } movement ? new RoutineBlock(movement, block.Seconds) : null)
            .OfType<RoutineBlock>();
        return new Routine(Guid.NewGuid(), new ValueList<RoutineBlock>(blocks));
    }

    [Fact]
    public void testEverySampleRoutineValidatesAsASampleShape()
    {
        Assert.Equal(9, Library.Routines.Count);
        foreach (var template in Library.Routines)
        {
            var routine = RoutineFrom(template);
            Assert.True(routine.Blocks.Count == template.Blocks.Count, $"{template.Id} has a dangling movement id");
            var problems = RoutineValidator.Validate(routine, Library, allowSampleShapes: true);
            Assert.True(problems.Count == 0, $"{template.Id} {template.Name}: {string.Join("; ", problems)}");
        }
    }

    [Fact]
    public void testNoSampleRoutineMeetsTheStrictContract()
    {
        foreach (var template in Library.Routines)
        {
            var problems = RoutineValidator.Validate(RoutineFrom(template), Library);
            Assert.True(problems.Count > 0, $"{template.Id} unexpectedly passes the generated-routine contract");
        }
    }

    [Fact]
    public void testMicroRoutineSamplesAreMicroEligibleAndLastOneMinute()
    {
        foreach (var template in Library.MicroRoutines)
        {
            Assert.Equal(60, template.TargetSeconds);
            Assert.True(template.Blocks.Sum(block => block.Seconds) == 60, template.Id);
            foreach (var block in template.Blocks)
            {
                var movement = Library.Movement(block.MovementId);
                Assert.True(movement?.MicroEligible == true, $"{template.Id} uses {block.MovementId}");
            }
        }
    }
}
