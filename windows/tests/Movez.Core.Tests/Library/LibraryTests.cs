using System.Text.Json.Nodes;
using Movez.Core.Library;
using Movez.Core.Scheduler;
using static Movez.Core.Tests.Library.TestLibraries;

namespace Movez.Core.Tests.Library;

/// <summary>The port of <c>Tests/movezTests/LibraryTests.swift</c>, method for method.</summary>
public class LibraryTests
{
    private static MovementLibrary library => BundledMovement;

    [Fact]
    public void testDecodesEveryMovement()
    {
        Assert.Equal(174, library.Movements.Count);
        Assert.Equal(79, library.MicroEligible.Count);
        Assert.Equal(79, library.MicroBreak.EligibleCount);
        Assert.Equal("4.3", library.Version);
    }

    [Fact]
    public void testBucketCounts()
    {
        var expected = new Dictionary<Bucket, int>
        {
            [Bucket.Flx] = 44, [Bucket.Cir] = 20, [Bucket.Str] = 58, [Bucket.Bal] = 30,
            [Bucket.Hwf] = 11, [Bucket.Eye] = 5, [Bucket.Bre] = 6,
        };
        Assert.Equal(7, BucketExtensions.AllCases.Count);
        foreach (var (bucket, count) in expected)
        {
            Assert.True(count == library.MovementsIn(bucket).Count, $"bucket {bucket.RawValue()}");
        }
        Assert.Equal(174, expected.Values.Sum());
        foreach (var info in library.Buckets)
        {
            Assert.True(expected.TryGetValue(info.Id, out var count) && count == info.Count,
                $"declared count for {info.Id.RawValue()}");
        }
    }

    [Fact]
    public void testRoutinesDecodeAndResolve()
    {
        Assert.Equal(9, library.Routines.Count);
        Assert.Equal(8, library.MicroRoutines.Count);
        foreach (var routine in library.Routines)
        {
            Assert.True(routine.SumOfBlocks == routine.TargetSeconds, $"routine {routine.Id}");
            Assert.True(routine.Blocks.Sum(block => block.Seconds) == routine.TargetSeconds, $"routine {routine.Id}");
            foreach (var block in routine.Blocks)
            {
                Assert.True(library.Movement(block.MovementId) is not null, $"routine {routine.Id} has a dangling movement id");
            }
        }
        foreach (var routine in library.MicroRoutines)
        {
            Assert.True(routine.SumOfBlocks == routine.TargetSeconds, $"micro routine {routine.Id}");
            Assert.Equal(60, routine.TargetSeconds);
            foreach (var block in routine.Blocks)
            {
                Assert.True(library.Movement(block.MovementId) is not null, $"micro routine {routine.Id}");
            }
        }
    }

    [Fact]
    public void testPresets()
    {
        Assert.Equal(3, library.Presets.Count);
        Preset? preset(PresetId id) => library.Presets.FirstOrDefault(candidate => candidate.Id == id);

        var fiftyFive = preset(PresetId.FiftyFiveFive);
        Assert.True(fiftyFive?.IsDefault);
        Assert.Equal([30], fiftyFive?.MicroBreaksAtMinutes);
        Assert.Equal(55, fiftyFive?.SitMinutes);
        Assert.Equal(5, fiftyFive?.BreakMinutes);
        Assert.Equal([PresetId.FiftyFiveFive], library.Presets.Where(candidate => candidate.IsDefault).Select(candidate => candidate.Id));

        Assert.Equal([30, 60], preset(PresetId.EightyFiveFive)?.MicroBreaksAtMinutes);
        Assert.Equal([], preset(PresetId.TwentyFiveFive)?.MicroBreaksAtMinutes);
        Assert.False(preset(PresetId.TwentyFiveFive)?.MicroDefaultOn);
        Assert.False(preset(PresetId.TwentyFiveFive)?.IsDefault);
    }

    [Fact]
    public void testEquipmentEnum()
    {
        Assert.Equal(4, EquipmentExtensions.AllCases.Count);
        AssertSetEqual(
            ["band", "kettlebell_or_dumbbell", "foam_roller", "ball"],
            EquipmentExtensions.AllCases.Select(equipment => equipment.RawValue()));
        Assert.Equal(18, library.Movements.Count(movement => movement.NeedsEquipment));
        Assert.Equal("Roller", Equipment.FoamRoller.DisplayName());
        Assert.Equal("Kettlebell or dumbbell", Equipment.KettlebellOrDumbbell.DisplayName());
    }

    [Fact]
    public void testFLX01DecodesExactly()
    {
        var movement = library.Movement("FLX-01");
        Assert.NotNull(movement);
        Assert.Equal("Standing hip flexor stretch", movement.Name);
        Assert.True(movement.MicroEligible);
        Assert.True(movement.PerSide);
        Assert.Equal([Region.Hip], movement.Regions);
        Assert.Equal(Bucket.Flx, movement.Bucket);
        Assert.Equal("Flexibility & mobility", movement.BucketName);
        Assert.Equal([MovementSetting.Stand], movement.Settings);
        Assert.Equal(1, movement.Difficulty);
        Assert.Empty(movement.EquipmentOptional);
        Assert.Equal("hip flexor shortening", movement.Counteracts);
        Assert.NotEmpty(movement.Instructions);
    }

    [Fact]
    public void testSTR17DecodesWithBand()
    {
        var movement = library.Movement("STR-17");
        Assert.NotNull(movement);
        Assert.Equal([Equipment.Band], movement.EquipmentOptional);
        Assert.True(movement.NeedsEquipment);
        Assert.Equal([Region.Shoulder], movement.Regions);
        Assert.Equal(Bucket.Str, movement.Bucket);
    }

    [Fact]
    public void testRegionsAndSettingsCoverTheSchema()
    {
        AssertSetEqual(RegionExtensions.AllCases.Select(region => region.RawValue()), library.Schema.Regions);
        AssertSetEqual(MovementSettingExtensions.AllCases.Select(setting => setting.RawValue()), library.Schema.Settings);
        AssertSetEqual(EquipmentExtensions.AllCases.Select(equipment => equipment.RawValue()), library.Schema.Equipment);
    }

    [Fact]
    public void testDesignRulesAndMicroSpec()
    {
        Assert.Equal(300, library.DesignRules.FullBreakSeconds);
        Assert.Equal(4, library.DesignRules.BlocksPerBreak.Standard);
        Assert.Equal(3, library.DesignRules.BlocksPerBreak.Min);
        Assert.Equal(5, library.DesignRules.BlocksPerBreak.Max);
        Assert.Equal(60, library.MicroBreak.Seconds);
        Assert.True(library.MicroBreak.Eligibility.NoFloor);
        Assert.True(library.MicroBreak.Eligibility.NoEquipment);
        Assert.Equal(8, library.ChainingRules.Count);
        Assert.Equal(6, library.BalanceProgression.Count);
        Assert.Equal(9, library.SittingEffects.Count);
    }

    [Fact]
    public void testValidationRejectsATruncatedLibrary()
    {
        var json = MovementJson();
        var movements = Assert.IsType<JsonArray>(json["movements"]);
        movements.RemoveAt(movements.Count - 1);

        var corrupted = MovementLibrary.Decode(Bytes(json));
        var error = ThrowsLibraryError(() => LibraryLoader.Validate(corrupted));
        Assert.Equal(LibraryErrorKind.Validation, error.Kind);
        Assert.True(error.Detail.Contains("173", StringComparison.Ordinal), error.Detail);
    }

    /// <summary>
    /// The worked-example routines are documentation nothing serves, so editing them must not
    /// stop the library loading; a dangling id in one still does (LIB-3).
    /// </summary>
    [Fact]
    public void testTheWorkedExampleRoutinesAreNotCounted()
    {
        var trimmed = MutatedLibrary(json =>
        {
            var routines = Assert.IsType<JsonArray>(json["routines"]);
            routines.RemoveAt(routines.Count - 1);
            var micro = Assert.IsType<JsonArray>(json["micro_routines"]);
            micro.RemoveAt(micro.Count - 1);
            var presets = Assert.IsType<JsonArray>(json["presets"]);
            foreach (var preset in presets.Where(preset => preset?["default"]?.GetValueKind() != System.Text.Json.JsonValueKind.True).ToList())
            {
                presets.Remove(preset);
            }
        });
        LibraryLoader.Validate(trimmed);

        var dangling = MutatedLibrary(json =>
        {
            var routines = Assert.IsType<JsonArray>(json["routines"]);
            var blocks = Assert.IsType<JsonArray>(routines[0]!["blocks"]);
            blocks[0]!["movement_id"] = "XYZ-99";
        });
        var error = ThrowsLibraryError(() => LibraryLoader.Validate(dangling));
        Assert.Equal(LibraryErrorKind.Validation, error.Kind);
        Assert.True(error.Detail.Contains("XYZ-99", StringComparison.Ordinal), error.Detail);
    }

    /// <summary>
    /// <c>micro_break.eligible_ids</c> lists the movements tagged Micro; the loader holds the list to
    /// the tags, so the JSON cannot say two different things (LIB-3).
    /// </summary>
    [Fact]
    public void testTheMicroListIsTheTaggedMovements()
    {
        AssertSetEqual(library.MicroBreak.EligibleIds, library.MicroEligible.Select(movement => movement.Id));
        Assert.Equal(library.MicroBreak.EligibleCount, library.MicroBreak.EligibleIds.Count);

        var stale = MutatedLibrary(json =>
        {
            var ids = Assert.IsType<JsonArray>(json["micro_break"]!["eligible_ids"]);
            ids.RemoveAt(ids.Count - 1);
        });
        var error = ThrowsLibraryError(() => LibraryLoader.Validate(stale));
        Assert.Equal(LibraryErrorKind.Validation, error.Kind);
        Assert.True(error.Detail.Contains("eligible_ids", StringComparison.Ordinal), error.Detail);
    }

    /// <summary>
    /// The presets in the JSON describe the cadences <see cref="SchedulerConfig.From"/> builds, which
    /// is what the app runs; the JSON's copy is not read, so this keeps the two from drifting.
    /// </summary>
    [Fact]
    public void testThePresetsAgreeWithTheSchedulerConfig()
    {
        foreach (var preset in library.Presets)
        {
            var config = SchedulerConfig.From(preset.Id, microOn: preset.MicroDefaultOn);
            Assert.True(config.SitSeconds == preset.SitMinutes * 60, preset.Id.RawValue());
            Assert.True(config.MicroEnabled == (preset.MicroBreaksAtMinutes.Count > 0), preset.Id.RawValue());
            if (!config.MicroEnabled)
            {
                continue;
            }
            var every = config.MicroEverySeconds;
            var expected = new List<int>();
            for (var seconds = every; seconds < config.SitSeconds; seconds += every)
            {
                expected.Add(seconds / 60);
            }
            Assert.Equal(expected, preset.MicroBreaksAtMinutes);
        }
    }

    // Version

    /// <summary>
    /// A library revision bumps the JSON's <c>version</c> and keeps the major version the resource is
    /// named after; the Settings footer shows whatever the JSON says.
    /// </summary>
    [Fact]
    public void testTheVersionAgreesWithTheFilename()
    {
        var major = library.Version.Split('.', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
        var expected = $"movement-library-v{major ?? ""}";
        Assert.True(expected == LibraryLoader.ResourceName, LibraryLoader.ResourceName);
    }

    // What a movement requires

    [Fact]
    public void testEveryMovementSaysWhatItRequires()
    {
        Assert.Equal(39, library.Movements.Count(movement => movement.Requires.Contains(Requirement.Floor)));
        Assert.Equal(
            ["FLX-16", "FLX-17", "FLX-29", "FLX-42", "STR-11", "STR-31", "STR-37", "STR-54"],
            Sorted(library.Movements.Where(movement => movement.Requires.Contains(Requirement.Wall)).Select(movement => movement.Id)));
        Assert.Equal(
            ["CIR-03", "CIR-17", "STR-07"],
            Sorted(library.Movements.Where(movement => movement.Requires.Contains(Requirement.Stairs)).Select(movement => movement.Id)));
        foreach (var movement in library.Movements.Where(movement => movement.Settings.Equals(new ValueList<MovementSetting>([MovementSetting.Floor]))))
        {
            Assert.True(movement.RequiresFloor, $"{movement.Id} can only be done on the floor");
        }
    }

    /// <summary>Only what is required is listed: a wall for balance, or a choice of surfaces, is not.</summary>
    [Fact]
    public void testOptionalSupportIsNotARequirement()
    {
        Assert.Equal([Requirement.Floor], library.Movement("FLX-03")!.Requires); // a wall or a chair will do
        Assert.Equal([], library.Movement("BAL-14")!.Requires); // fingertips on a wall are optional
        Assert.Equal([], library.Movement("FLX-30")!.Requires); // half-kneel or stand
        Assert.Equal([], library.Movement("BAL-16")!.Requires); // desk or wall
        Assert.Equal([Requirement.Floor], library.Movement("STR-03")!.Requires); // sitting on the floor
    }

    [Fact]
    public void testNothingThatNeedsTheFloorIsMicro()
    {
        Assert.True(library.MicroEligible.All(movement => !movement.RequiresFloor));
    }

    [Fact]
    public void testValidationRejectsAFloorMovementTaggedMicro()
    {
        var json = MovementJson();
        var movements = Assert.IsType<JsonArray>(json["movements"]);
        var index = IndexOf(movements, "id", "STR-39");
        var previous = IndexOf(movements, "id", "STR-48");
        movements[index]!["micro_eligible"] = true;
        movements[previous]!["micro_eligible"] = false;

        var mutated = MovementLibrary.Decode(Bytes(json));
        var error = ThrowsLibraryError(() => LibraryLoader.Validate(mutated));
        Assert.Equal(LibraryError.Validation("STR-39 needs the floor but is tagged Micro"), error);
    }

    // Families

    [Fact]
    public void testEveryFamilyIsDeclaredAndHasAtLeastTwoMembers()
    {
        var declared = new HashSet<string>(library.Families.Select(family => family.Id), StringComparer.Ordinal);
        Assert.True(declared.Count == library.Families.Count, "a family is declared twice");
        foreach (var movement in library.Movements)
        {
            if (movement.Family is { } family)
            {
                Assert.True(declared.Contains(family), $"{movement.Id} names {family}");
            }
        }
        foreach (var family in library.Families)
        {
            var members = library.Movements.Where(movement => movement.Family == family.Id).ToList();
            Assert.True(members.Count >= 2, family.Id);
            Assert.False(string.IsNullOrEmpty(family.Name), family.Id);
        }
    }

    /// <summary>
    /// The two cases that prompted families: a calf raise and its held twin served back to back,
    /// and three hip-flexor stretches in one day.
    /// </summary>
    [Fact]
    public void testTheNearDuplicatesThatPromptedFamiliesShareOne()
    {
        var index = new FamilyIndex(library);
        Assert.Equal(index.Key("STR-26"), index.Key("BAL-13"));
        Assert.Single(index.Keys(["FLX-01", "FLX-02", "FLX-03", "BAL-18"]));
        Assert.Equal("CIR-01", index.Key("CIR-01")); // a movement outside a family is a family of one
        Assert.Equal("XYZ-99", index.Key("XYZ-99")); // an id the library no longer has is a family of one
    }

    [Fact]
    public void testFamilyRecencyIsSummedAcrossMembers()
    {
        var index = new FamilyIndex(library);
        var scores = index.Scores(new Dictionary<string, double> { ["FLX-01"] = 1, ["FLX-02"] = 0.5, ["CIR-01"] = 1 });
        Assert.Equal(1.5, scores[index.Key("FLX-03")]);
        Assert.Equal(1, scores["CIR-01"]);
    }

    [Fact]
    public void testValidationRejectsAnUndeclaredFamily()
    {
        var mutated = MutatedLibrary(json =>
        {
            var movements = Assert.IsType<JsonArray>(json["movements"]);
            var index = IndexOf(movements, "id", "CIR-01");
            movements[index]!["family"] = "walks";
        });
        var error = ThrowsLibraryError(() => LibraryLoader.Validate(mutated));
        Assert.Equal(LibraryError.Validation("CIR-01 names the undeclared family walks"), error);
    }

    [Fact]
    public void testValidationRejectsAFamilyOfOne()
    {
        var mutated = MutatedLibrary(json =>
        {
            var families = Assert.IsType<JsonArray>(json["families"]);
            families.Add(new JsonObject { ["id"] = "walks", ["name"] = "Walks" });
            var movements = Assert.IsType<JsonArray>(json["movements"]);
            var index = IndexOf(movements, "id", "CIR-01");
            movements[index]!["family"] = "walks";
        });
        var error = ThrowsLibraryError(() => LibraryLoader.Validate(mutated));
        Assert.Equal(LibraryError.Validation("family walks has fewer than two movements"), error);
    }

    /// <summary>The bundled JSON, changed by <paramref name="mutate"/> and decoded without validation.</summary>
    private static MovementLibrary MutatedLibrary(Action<JsonObject> mutate)
    {
        var json = MovementJson();
        mutate(json);
        return MovementLibrary.Decode(Bytes(json));
    }

    private static List<string> Sorted(IEnumerable<string> ids)
    {
        var list = ids.ToList();
        list.Sort(StringComparer.Ordinal);
        return list;
    }

    // Sides

    /// <summary>
    /// Both hands can circle their thumbs or turn their forearms at the same time, so the minute
    /// is not split.
    /// </summary>
    [Fact]
    public void testTheHandMovementsDoneWithBothHandsAtOnceHaveNoSides()
    {
        foreach (var id in new[] { "HWF-07", "HWF-08" })
        {
            Assert.False(library.Movement(id)!.PerSide, id);
        }
    }

    /// <summary>
    /// A movement that alternates rep by rep has no left half and right half, so the break never
    /// chimes halfway or says "THEN RIGHT" over instructions that say to alternate.
    /// </summary>
    [Fact]
    public void testAlternatingMovementsHaveNoSides()
    {
        var alternating = new[] { "FLX-09", "FLX-27", "CIR-19", "STR-06", "STR-12", "STR-13", "BAL-11", "BAL-12", "BAL-21" };
        foreach (var id in alternating)
        {
            Assert.False(library.Movement(id)!.PerSide, id);
        }
        foreach (var movement in library.Movements.Where(movement => movement.PerSide))
        {
            Assert.False(movement.Instructions.ToLowerInvariant().Contains("alternat", StringComparison.Ordinal),
                $"{movement.Id} alternates but is split into sides");
        }
    }

    /// <summary>
    /// A movement held on one side and then the other is split into sides, so the break chimes at
    /// the switch and shows which side is on, rather than leaving the user to guess at halfway.
    /// </summary>
    [Fact]
    public void testMovementsHeldOneSideThenTheOtherHaveSides()
    {
        foreach (var id in new[] { "CIR-05", "FLX-33", "BAL-04", "BAL-26" })
        {
            var movement = library.Movement(id);
            Assert.NotNull(movement);
            Assert.True(movement.PerSide, id);
            Assert.True(movement.Dose.EndsWith("/side", StringComparison.Ordinal), $"{id} dose {movement.Dose}");
        }
        // The wording that asks for the other side once the first is done. An unsplit movement
        // that uses it is one the user has to time by hand. "Switch sides" mid-sentence is left
        // alone: CIR-13 and STR-43 use it for alternating rep by rep, which has no sides.
        var closingSwitches = new[] { "switch sides.", "switch legs." };
        var switchPhrases = new[] { "repeat on the other side", "do both feet", "swap which foot", "swap the front foot" };
        foreach (var movement in library.Movements.Where(movement => !movement.PerSide))
        {
            var text = movement.Instructions.ToLowerInvariant();
            foreach (var ending in closingSwitches)
            {
                Assert.False(text.EndsWith(ending, StringComparison.Ordinal), $"{movement.Id} ends \"{ending}\" but has no sides");
            }
            foreach (var phrase in switchPhrases)
            {
                Assert.False(text.Contains(phrase, StringComparison.Ordinal), $"{movement.Id} says \"{phrase}\" but has no sides");
            }
        }
    }

    // v4.2 additions

    [Fact]
    public void testTheFifteenNewMovementsFillTheGaps()
    {
        var added = Enumerable.Range(39, 6).Select(number => $"FLX-{number}")
            .Concat(Enumerable.Range(51, 8).Select(number => $"STR-{number}"))
            .Append("BAL-30");
        foreach (var id in added)
        {
            var movement = library.Movement(id);
            Assert.True(movement is not null, id);
            Assert.False(movement.NeedsEquipment, id);
            Assert.True(movement.Difficulty <= 2, $"{id} would wait behind the difficulty-3 unlock");
        }
        Assert.Equal(["FLX-41", "FLX-42", "STR-51", "STR-52", "STR-54"],
            Sorted(library.MovementsIn(Region.Arm).Select(movement => movement.Id)));
        var index = new FamilyIndex(library);
        Assert.Equal(index.Key("STR-58"), index.Key("FLX-09")); // the lateral lunge is the Cossack squat's strength twin
        Assert.Equal(index.Key("FLX-43"), index.Key("FLX-23"));
        Assert.Equal(index.Key("STR-54"), index.Key("STR-19"));
    }

    /// <summary>Isometrics squeeze with both arms at once; the lateral lunge alternates.</summary>
    [Fact]
    public void testTheNewMovementsThatUseBothSidesTogetherHaveNoSides()
    {
        foreach (var id in new[] { "STR-51", "STR-52", "STR-54", "STR-57", "STR-58", "BAL-30" })
        {
            Assert.False(library.Movement(id)!.PerSide, id);
        }
    }

    // Core

    [Fact]
    public void testTheCoreMovementsAreStrengthAndWorkTheCore()
    {
        var core = Enumerable.Range(39, 12)
            .Select(number => library.Movement($"STR-{number}"))
            .OfType<Movement>()
            .ToList();
        Assert.Equal(
            [
                "Crunch", "Sit-up", "Lying leg raise", "Scissor kicks", "Bicycle crunch", "Reverse crunch",
                "Hollow body hold", "Alternating heel taps", "V-up", "Standing oblique crunch", "Desk plank",
                "Seated knee tucks",
            ],
            core.Select(movement => movement.Name));
        foreach (var movement in core)
        {
            Assert.Equal(Bucket.Str, movement.Bucket);
            Assert.True(movement.Regions.Contains(Region.LumbarCore), movement.Id);
            Assert.False(movement.NeedsEquipment, movement.Id);
        }
        // Core work for anyone who won't get down on the floor.
        Assert.Equal(["STR-48", "STR-49", "STR-50"], core.Where(movement => !movement.RequiresFloor).Select(movement => movement.Id));
    }

    [Fact]
    public void testMissingResourceSurfacesAnError()
    {
        var path = "/nonexistent/movement-library-v4.json";
        var error = ThrowsLibraryError(() => LibraryLoader.Load(path));
        Assert.Equal(LibraryErrorKind.Unreadable, error.Kind);
    }
}
