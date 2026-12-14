using System.Text.Json;
using System.Text.Json.Nodes;
using Movez.Core.Library;
using static Movez.Core.Tests.Library.TestLibraries;

namespace Movez.Core.Tests.Library;

/// <summary>The port of <c>Tests/movezTests/StrengthLibraryTests.swift</c>, method for method.</summary>
public sealed class StrengthLibraryTests : IDisposable
{
    /// <summary>Scratch directories written by this test, removed when it ends (Swift's teardown block).</summary>
    private readonly List<string> scratch = [];

    private static MovementLibrary movementLibrary => BundledMovement;

    private static StrengthLibrary library => BundledStrength;

    public void Dispose()
    {
        foreach (var directory in scratch.Where(Directory.Exists))
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void testDecodesEveryMovement()
    {
        Assert.Equal(151, library.Movements.Count);
        Assert.Equal("strength", library.Mode);
        Assert.Equal("1", library.Version);
    }

    [Fact]
    public void testBucketCounts()
    {
        var expected = new Dictionary<StrengthBucket, int>
        {
            [StrengthBucket.Sqt] = 18, [StrengthBucket.Hng] = 18, [StrengthBucket.Psh] = 15, [StrengthBucket.Pul] = 18,
            [StrengthBucket.Bic] = 6, [StrengthBucket.Tri] = 6, [StrengthBucket.Cor] = 18, [StrengthBucket.Acc] = 11,
            [StrengthBucket.End] = 41,
        };
        Assert.Equal(9, StrengthBucketExtensions.AllCases.Count);
        Assert.Equal(
            [
                StrengthBucket.Sqt, StrengthBucket.Hng, StrengthBucket.Psh, StrengthBucket.Pul, StrengthBucket.Bic,
                StrengthBucket.Tri, StrengthBucket.Cor, StrengthBucket.Acc, StrengthBucket.End,
            ],
            library.Buckets.Select(info => info.Id));
        foreach (var (bucket, count) in expected)
        {
            Assert.True(count == library.MovementsIn(bucket).Count, $"bucket {bucket.RawValue()}");
        }
        Assert.Equal(151, expected.Values.Sum());
        foreach (var info in library.Buckets)
        {
            Assert.True(expected.TryGetValue(info.Id, out var count) && count == info.Count,
                $"declared count for {info.Id.RawValue()}");
        }
    }

    [Fact]
    public void testTheMicroPoolIsEveryEndMovement()
    {
        Assert.Equal(41, library.MicroEligible.Count);
        Assert.True(library.MicroEligible.All(movement => movement.Bucket == StrengthBucket.End));
        AssertSetEqual(
            library.MicroEligible.Select(movement => movement.Id),
            library.MovementsIn(StrengthBucket.End).Select(movement => movement.Id));
    }

    /// <summary>
    /// The arm buckets have no kettlebell move, since one bell suits no curl or triceps move, and
    /// bodyweight-only users still have two biceps and three triceps moves (DECISIONS 70).
    /// </summary>
    [Fact]
    public void testTheArmBucketsAreDumbbellOrBodyweight()
    {
        foreach (var bucket in new[] { StrengthBucket.Bic, StrengthBucket.Tri })
        {
            var movements = library.MovementsIn(bucket);
            Assert.True(movements.All(movement => !movement.Equipment.Contains(StrengthEquipment.Kettlebell)), bucket.RawValue());
            Assert.True(movements.All(movement => movement.Regions.Contains(Region.Arm)), bucket.RawValue());
        }
        Assert.Equal(["BIC-03", "BIC-06"],
            library.MovementsIn(StrengthBucket.Bic).Where(movement => movement.IsBodyweight).Select(movement => movement.Id));
        Assert.Equal(["TRI-02", "TRI-03", "TRI-05"],
            library.MovementsIn(StrengthBucket.Tri).Where(movement => movement.IsBodyweight).Select(movement => movement.Id));
    }

    /// <summary>
    /// Every equipment move can be a working set; of the bodyweight moves only the agreed list and
    /// the whole of Core can (DECISIONS 71).
    /// </summary>
    [Fact]
    public void testVigorousIsEveryEquipmentMoveAndTheAgreedBodyweightMoves()
    {
        Assert.True(library.Movements.Where(movement => !movement.IsBodyweight).All(movement => movement.Vigorous));
        var bodyweightVigorous = library.Movements
            .Where(movement => movement.IsBodyweight && movement.Vigorous)
            .Select(movement => movement.Id)
            .ToHashSet(StringComparer.Ordinal);
        var core = library.MovementsIn(StrengthBucket.Cor)
            .Where(movement => movement.IsBodyweight)
            .Select(movement => movement.Id)
            .ToHashSet(StringComparer.Ordinal);
        Assert.Equal(11, core.Count);
        AssertSetEqual(
            core.Union(["PSH-04", "PSH-05", "PSH-07", "PSH-08", "HNG-02", "HNG-06", "TRI-03"]),
            bodyweightVigorous);
    }

    [Fact]
    public void testEveryOverlapResolvesToAMovementLibraryMovement()
    {
        var overlaps = library.Movements.Select(movement => movement.V4Overlap).OfType<StrengthOverlap>().ToList();
        Assert.NotEmpty(overlaps);
        foreach (var overlap in overlaps)
        {
            Assert.True(movementLibrary.Movement(overlap.Id) is not null, overlap.Id);
        }
    }

    [Fact]
    public void testTheFieldsTheBuildersNeedAreDecoded()
    {
        Assert.Contains(library.Movements, movement => movement.Regions.Contains(Region.Arm));
        Assert.Contains(library.Movements, movement => movement.Load is not null);
        Assert.Contains(library.Movements, movement => movement.GripDemand);
        Assert.Contains(library.Movements, movement => movement.OnFloor);
        Assert.Contains(library.Movements, movement => movement.Equipment.Contains(StrengthEquipment.Kettlebell));
        Assert.Contains(library.Movements, movement => movement.V4Overlap?.Kind == StrengthOverlapKind.Same);
        AssertSetEqual([30, 60], library.Movements.Select(movement => movement.BlockSeconds));
        foreach (var movement in library.Movements)
        {
            Assert.False(string.IsNullOrEmpty(movement.Dose), movement.Id);
            Assert.False(string.IsNullOrEmpty(movement.Instructions), movement.Id);
            Assert.True(movement.Settings.Count > 0, movement.Id);
            Assert.True(movement.Difficulty is >= 1 and <= 3, movement.Id);
            Assert.True(movement.IsBodyweight == (movement.Load is null), $"{movement.Id} load agrees with its equipment");
        }
    }

    // Malformed files

    [Fact]
    public void testATruncatedFileThrows()
    {
        var data = StrengthLibraryLoader.BundledData();
        Assert.NotNull(data);
        var path = Write(data.AsSpan(0, data.Length / 2).ToArray());
        var error = ThrowsLibraryError(() => StrengthLibraryLoader.Load(path, movementLibrary));
        Assert.Equal(LibraryErrorKind.Decoding, error.Kind);
    }

    [Fact]
    public void testADuplicateIdThrows()
    {
        var path = MutatedCopy(json =>
        {
            var movements = Assert.IsType<JsonArray>(json["movements"]);
            var first = movements[0]!["id"]!.GetValue<string>();
            movements[1]!["id"] = first;
        });
        var error = ThrowsLibraryError(() => StrengthLibraryLoader.Load(path, movementLibrary));
        Assert.Equal(LibraryErrorKind.Validation, error.Kind);
        Assert.True(error.Detail.StartsWith("duplicate strength movement ids", StringComparison.Ordinal), error.Detail);
    }

    [Fact]
    public void testAnUnknownOverlapThrows()
    {
        var path = MutatedCopy(json =>
        {
            var movements = Assert.IsType<JsonArray>(json["movements"]);
            movements[0]!["v4_overlap"] = new JsonObject { ["id"] = "XYZ-99", ["kind"] = "same" };
        });
        var error = ThrowsLibraryError(() => StrengthLibraryLoader.Load(path, movementLibrary));
        Assert.Equal(LibraryErrorKind.Validation, error.Kind);
        Assert.True(error.Detail.EndsWith("overlaps the unknown movement XYZ-99", StringComparison.Ordinal), error.Detail);
    }

    [Fact]
    public void testAnEquipmentMoveThatIsNotVigorousThrows()
    {
        var path = MutatedCopy(json =>
        {
            var movements = Assert.IsType<JsonArray>(json["movements"]);
            var index = IndexOf(movements, "id", "BIC-01");
            movements[index]!["vigorous"] = false;
        });
        var error = ThrowsLibraryError(() => StrengthLibraryLoader.Load(path, movementLibrary));
        Assert.Equal(LibraryErrorKind.Validation, error.Kind);
        Assert.Equal("BIC-01 lists equipment but is not vigorous", error.Detail);
    }

    /// <summary>Each structural check refuses its own kind of bad edit, with the reason it names (LIB-4).</summary>
    [Fact]
    public void testTheStructuralChecksEachRefuseTheirEdit()
    {
        AssertRefused("the strength library declares mode movement", json => json["mode"] = "movement");
        AssertRefused("expected 151 strength movements, found 150", json =>
        {
            var movements = Assert.IsType<JsonArray>(json["movements"]);
            movements.RemoveAt(IndexOf(movements, "id", "ACC-01"));
        });
        AssertRefused("the strength library must declare each of its 9 buckets once", json =>
        {
            var buckets = Assert.IsType<JsonArray>(json["buckets"]);
            buckets.Add(buckets[0]!.DeepClone());
        });
        AssertRefused("strength bucket SQT declares 19 movements, found 18", json =>
        {
            var buckets = Assert.IsType<JsonArray>(json["buckets"]);
            buckets[0]!["count"] = 19;
        });
        AssertRefused("SQT-01 is filed under HNG", json =>
        {
            var movements = Assert.IsType<JsonArray>(json["movements"]);
            var sqt = IndexOf(movements, "id", "SQT-01");
            var hng = IndexOf(movements, "id", "HNG-01");
            movements[sqt]!["bucket"] = "HNG";
            movements[hng]!["bucket"] = "SQT";
        });
        AssertRefused("SQT-01 is micro-eligible outside END", json =>
        {
            var movements = Assert.IsType<JsonArray>(json["movements"]);
            movements[IndexOf(movements, "id", "SQT-01")]!["micro_eligible"] = true;
        });
        AssertRefused("expected 41 micro-eligible END movements, found 40", json =>
        {
            var movements = Assert.IsType<JsonArray>(json["movements"]);
            var index = movements.ToList().FindIndex(movement =>
                movement?["bucket"]?.GetValue<string>() == "END"
                && movement["micro_eligible"]?.GetValueKind() == JsonValueKind.True);
            Assert.True(index >= 0);
            movements[index]!["micro_eligible"] = false;
        });
    }

    private void AssertRefused(string reason, Action<JsonObject> mutate)
    {
        var path = MutatedCopy(mutate);
        var error = ThrowsLibraryError(() => StrengthLibraryLoader.Load(path, movementLibrary));
        Assert.Equal(LibraryError.Validation(reason), error);
    }

    [Fact]
    public void testMissingResourceSurfacesAnError()
    {
        var path = "/nonexistent/strength-library-v1.json";
        var error = ThrowsLibraryError(() => StrengthLibraryLoader.Load(path, movementLibrary));
        Assert.Equal(LibraryErrorKind.Unreadable, error.Kind);
    }

    // Helpers

    /// <summary>The bundled JSON, changed by <paramref name="mutate"/> and written to a scratch file.</summary>
    private string MutatedCopy(Action<JsonObject> mutate)
    {
        var json = StrengthJson();
        mutate(json);
        return Write(Bytes(json));
    }

    /// <summary>Writes <paramref name="data"/> to a fresh temporary directory that is removed when the test ends.</summary>
    private string Write(byte[] data)
    {
        var directory = Path.Combine(Path.GetTempPath(), $"StrengthLibraryTests-{Guid.NewGuid()}");
        Directory.CreateDirectory(directory);
        scratch.Add(directory);
        var path = Path.Combine(directory, "strength-library-v1.json");
        File.WriteAllBytes(path, data);
        return path;
    }
}
