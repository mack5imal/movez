using Movez.Core.Library;

namespace Movez.Core.Tests.Library;

public sealed class SubstitutionsTests
{
    private static MovementLibrary Library => TestLibraries.BundledMovement;

    private static List<string> Peers(string id)
    {
        var movement = Library.Movement(id);
        Assert.NotNull(movement);
        return Substitutions.BodyweightPeers(movement, Library).Select(peer => peer.Id).ToList();
    }

    [Fact]
    public void testExplicitRule6Swaps()
    {
        Assert.Equal("STR-04", Peers("STR-09").FirstOrDefault());
        Assert.Equal("CIR-12", Peers("CIR-18").FirstOrDefault());
        Assert.Equal(["FLX-18", "STR-16"], Peers("STR-17"));
    }

    [Fact]
    public void testEveryEquipmentMovementHasABodyweightPeer()
    {
        var equipmentMovements = Library.Movements.Where(movement => movement.NeedsEquipment).ToList();
        Assert.Equal(18, equipmentMovements.Count);
        foreach (var movement in equipmentMovements)
        {
            var peers = Substitutions.BodyweightPeers(movement, Library);
            Assert.True(peers.Count > 0, $"{movement.Id} has no bodyweight peer");
            foreach (var peer in peers)
            {
                Assert.False(peer.NeedsEquipment, $"peer {peer.Id} for {movement.Id} also needs equipment");
                Assert.NotEqual(movement.Id, peer.Id);
            }
            Assert.NotNull(Substitutions.BodyweightPeer(movement, Library));
        }
    }

    [Fact]
    public void testPeersSharePurposeOrRegion()
    {
        foreach (var movement in Library.Movements.Where(movement => movement.NeedsEquipment))
        {
            var best = Substitutions.BodyweightPeer(movement, Library);
            Assert.NotNull(best);
            var sharesPurpose = best.Counteracts == movement.Counteracts;
            var sharesRegion = best.SharedRegions(movement).Count > 0;
            Assert.True(sharesPurpose || sharesRegion, $"{movement.Id} -> {best.Id} shares neither purpose nor region");
        }
    }

    [Fact]
    public void testFootRollerFallsBackAcrossBuckets()
    {
        // FLX-38 is the only foot-roller movement and has no equipment-free peer inside FLX.
        var peers = Peers("FLX-38");
        Assert.NotEmpty(peers);
        var best = Library.Movement(peers[0]);
        Assert.NotNull(best);
        Assert.Contains(Region.FootShin, best.Regions);
    }

    [Fact]
    public void testBodyweightMovementsHaveNoPeers()
    {
        var movement = Library.Movement("FLX-01");
        Assert.NotNull(movement);
        Assert.Empty(Substitutions.BodyweightPeers(movement, Library));
        Assert.Null(Substitutions.BodyweightPeer(movement, Library));
    }

    [Fact]
    public void testResolveKeepsMovementWhenEquipmentIsOwned()
    {
        var banded = Library.Movement("STR-17");
        Assert.NotNull(banded);
        Assert.Equal("STR-17", Substitutions.Resolve(banded, new HashSet<Equipment> { Equipment.Band }, Library).Id);
        Assert.Equal("FLX-18", Substitutions.Resolve(banded, new HashSet<Equipment>(), Library).Id);
        Assert.Equal("FLX-18", Substitutions.Resolve(banded, new HashSet<Equipment> { Equipment.Ball }, Library).Id);
    }
}
