using Movez.Core.Routine;

namespace Movez.Core.Tests.Routine;

/// <summary>
/// Holds <see cref="SplitMix64"/> to numbers the Swift generator produced. The vectors were printed
/// by compiling <c>Sources/movez/Routine/SeededRandom.swift</c> unchanged with a one-off driver
/// (recorded in the phase 4 evidence, not kept in the repo); every pick both apps make is drawn
/// from this generator and these seeds, so a single differing bit here would move every routine.
/// </summary>
public class SeededRandomVectorsTests
{
    public static TheoryData<string, long, ulong, ulong[]> SeedVectors => new()
    {
        {
            "2026-09-07", 0, 6105847281128915303UL,
            [
                3603675545465285612UL, 6985879049615972063UL, 16169075996630371238UL, 7838053871572004227UL,
                9230769120840891835UL, 3223726287564627603UL, 6533526495851751848UL, 4354259671821017908UL,
                11963044571034737257UL, 17958868361849129057UL,
            ]
        },
        {
            "2026-09-07", 1, 6105846181617287092UL,
            [
                14620929667465289661UL, 10748423704760572447UL, 14898743411863485932UL, 5799581699010831537UL,
                8290345174782788813UL, 4727145663296618230UL, 12601683082264383261UL, 6734659228695025486UL,
                16711957475438497382UL, 8628201222232554097UL,
            ]
        },
        {
            "2026-12-31", 7, 13621443032582762521UL,
            [
                16440561476475983008UL, 4163644569998901502UL, 15400731831956286958UL, 11386257100022141965UL,
                2570035036171444396UL, 490686271769156784UL, 4570518972363198606UL, 5832960213317080301UL,
                8046337530385470981UL, 11934739898331227755UL,
            ]
        },
        {
            // A negative index folds in its two's-complement bits, as Swift's UInt64(bitPattern:) does.
            "1999-01-01", -1, 367064368776448122UL,
            [
                6112348912366672219UL, 11551502702865379811UL, 5300501919506718206UL, 10346866904562089442UL,
                4329847887151805379UL, 15268012567034156596UL, 11070833093746360022UL, 8040099368947282973UL,
                18367090030808079385UL, 5889702999596028124UL,
            ]
        },
        {
            // The micro-break seeds are 1_000 + the day's micro emphasis index.
            "2026-02-29", 1000, 15609350578519597418UL,
            [
                9270551853617886798UL, 9490994031708952638UL, 3745292569081309056UL, 11922582400331539844UL,
                9648182764341809215UL, 8156961145837536388UL, 6890305948799891837UL, 17073902735192152293UL,
                10874622070616019031UL, 13723166678704759010UL,
            ]
        },
    };

    [Theory]
    [MemberData(nameof(SeedVectors))]
    public void TheSeedAndTenDrawsMatchSwift(string day, long index, ulong seed, ulong[] draws)
    {
        Assert.Equal(seed, SplitMix64.Seed(day, index));
        var rng = new SplitMix64(seed);
        Assert.Equal(draws, Enumerable.Range(0, draws.Length).Select(_ => rng.Next()).ToArray());
    }

    [Fact]
    public void SeedZeroMatchesSwift()
    {
        var rng = new SplitMix64(0);
        ulong[] expected =
        [
            16294208416658607535UL, 7960286522194355700UL, 487617019471545679UL, 17909611376780542444UL,
            1961750202426094747UL, 6038094601263162090UL, 3207296026000306913UL, 14232521865600346940UL,
            4532161160992623299UL, 17561866513979060390UL,
        ];
        Assert.Equal(expected, Enumerable.Range(0, 10).Select(_ => rng.Next()).ToArray());
    }

    [Fact]
    public void UnitIntervalMatchesSwiftToTheBit()
    {
        var rng = new SplitMix64(SplitMix64.Seed("2026-09-07", 0));
        long[] expectedBits =
        [
            4596206449090272308, 4600493767427296516, 4606070276184256089, 4601325969401862954, 4602682431030062007,
        ];
        Assert.Equal(expectedBits, Enumerable.Range(0, 5).Select(_ => BitConverter.DoubleToInt64Bits(rng.UnitInterval())).ToArray());
    }

    [Fact]
    public void WeightedIndexMatchesSwift()
    {
        var rng = new SplitMix64(42);
        double[] weights = [1.0, 0.5, 1.0 / 6.0, 2.0, 0.0, 1.0 / 3.0];
        Assert.Equal([3, 0, 1, 1, 0, 3, 0, 3, 1, 3], Enumerable.Range(0, 10).Select(_ => rng.WeightedIndex(weights)).ToArray());

        var empty = new SplitMix64(42);
        Assert.Null(empty.WeightedIndex([0, 0]));
    }

    [Fact]
    public void ShuffledMatchesSwift()
    {
        var rng = new SplitMix64(7);
        Assert.Equal([8, 1, 5, 9, 0, 4, 3, 2, 6, 7], rng.Shuffled(Enumerable.Range(0, 10)));
        Assert.Equal([3, 2, 8, 9, 0, 7, 6, 4, 1, 5], rng.Shuffled(Enumerable.Range(0, 10)));
    }

    [Fact]
    public void ACopyReplaysTheSameDrawsAsSwiftsValueTypeDoes()
    {
        var rng = new SplitMix64(SplitMix64.Seed("2026-09-07", 0));
        rng.Next();
        var copy = rng;
        Assert.Equal(rng.Next(), copy.Next());
    }
}
