using System.Collections.Generic;
using HKSS.Core;
using Newtonsoft.Json.Linq;
using Xunit;

namespace HKSS.Core.Tests;

public sealed class BenchAndLinkTests
{
    [Theory]
    [InlineData("Room_nailmaster", "Howling Cliffs", "Mato's Hut")]
    [InlineData("Fungus1_15", "Greenpath", "Nailmaster Sheo")]
    [InlineData("Fungus1_37", "Greenpath", "Stone Sanctuary")]
    [InlineData("Fungus2_13", "Fungal Wastes", "Bretta")]
    [InlineData("Ruins1_18", "City of Tears", "Watcher's Spire")]
    [InlineData("Deepnest_East_06", "Kingdom's Edge", "Oro's Bench")]
    [InlineData("Fungus1_24", "Queen's Gardens", "Cornifer")]
    public void BenchCatalog_NamesHollowKnightBenchesByTheirScene(string scene, string area, string name)
    {
        Assert.Equal((area, name), BenchCatalog.ResolveNames(GameId.HollowKnight, scene, "RestBench"));
    }

    [Fact]
    public void BenchCatalog_UsesRoomSubZonesWhenProvided()
    {
        BenchCatalog.RoomNames = scene => scene switch
        {
            "Song_Enclave" => ("Choral Chambers", "Songclave"),
            "Dock_01" => ("Deep Docks", "Deep Docks Bench Shaft"),
            _ => null,
        };
        try
        {
            // Catalogued benches keep their name but take the room's sub-zone.
            Assert.Equal(("Choral Chambers", "Songclave"), BenchCatalog.ResolveNames(GameId.Silksong, "Song_Enclave", "RestBench"));
            // Uncatalogued benches are named after their room, without repeating the sub-zone.
            Assert.Equal(("Deep Docks", "Bench Shaft"), BenchCatalog.ResolveNames(GameId.Silksong, "Dock_01", "RestBench"));
            // Unknown rooms fall back to the map zone.
            Assert.Equal(("Hunters Nest", "Ant 04"), BenchCatalog.ResolveNames(GameId.Silksong, "Ant_04", "RestBench", "HUNTERS_NEST"));
        }
        finally
        {
            BenchCatalog.RoomNames = null;
        }
    }

    [Fact]
    public void BenchStore_RecordsDeduplicatesGroupsAndSerializes()
    {
        var store = new BenchStore(GameId.HollowKnight);

        Assert.False(store.RecordBench("Town", "HKSS_Gate_Respawn"));
        Assert.False(store.RecordBench("Tut_01", "Death Respawn Marker Init"));

        Assert.True(store.RecordBench("Town", "RestBench", 1, "TOWN"));
        Assert.False(store.RecordBench("Town", "RestBench", 1, "TOWN"));
        Assert.True(store.RecordBench("Ruins1_29", "RestBench", 1, "CITY"));
        Assert.True(store.RecordBench("Custom_Room_01", "Bench_Left", 1, null));

        Assert.Equal(3, store.Count);
        Assert.Equal("Custom_Room_01", store.LastBench?.SceneName);

        var groups = store.GetGroupedByArea("city");
        Assert.Single(groups);
        Assert.Equal("City of Tears", groups[0].Area);
        Assert.Equal("City Storerooms", groups[0].Benches[0].DisplayName);

        string json = store.Serialize();
        var reloaded = new BenchStore(GameId.HollowKnight);
        reloaded.LoadFromJson(json);
        Assert.Equal(3, reloaded.Count);
        Assert.Equal("Custom_Room_01", reloaded.LastBench?.SceneName);
    }

    [Fact]
    public void GiftProtocol_ClassifiesTraitsAndFallbackCleanly()
    {
        var geoGift = GiftProtocol.CreateGeoGift(0, 1, 2, 250);
        Assert.Equal((GiftEffectKind.Geo, 250), GiftProtocol.ClassifyGift(geoGift));

        var eggGift = GiftProtocol.CreateRancidEggGift(0, 1, 2);
        Assert.Equal((GiftEffectKind.RancidEgg, 1), GiftProtocol.ClassifyGift(eggGift));

        var healGift = new ApGift
        {
            ItemName = "Apple",
            Amount = 2,
            Traits = new List<ApGiftTrait> { new() { Trait = "Food" } },
        };
        Assert.Equal((GiftEffectKind.Heal, 2), GiftProtocol.ClassifyGift(healGift));

        var trapGift = new ApGift
        {
            ItemName = "Ice Trap",
            Amount = 1,
            Traits = new List<ApGiftTrait> { new() { Trait = "Trap" } },
        };
        Assert.Equal((GiftEffectKind.Trap, 1), GiftProtocol.ClassifyGift(trapGift));

        var unknownGift = new ApGift
        {
            ItemName = "Mysterious Widget",
            Amount = 1,
            ItemValue = 200,
        };
        Assert.Equal((GiftEffectKind.Geo, 100), GiftProtocol.ClassifyGift(unknownGift));
    }

    [Fact]
    public void LinkMath_ParsesKnockbackPacketAndClampsPools()
    {
        Assert.Equal(99, LinkMath.ComputePredictedPool(90, 25, 0, LinkMath.HkBaseSoulCapacity));
        Assert.Equal(0, LinkMath.ComputePredictedPool(10, -50, 0, LinkMath.HkBaseSoulCapacity));
        Assert.Equal(66, LinkMath.ComputeLocalTarget(99, 0, LinkMath.HkBaseSoulCapacity, 66));
        Assert.Equal(40, LinkMath.ComputeLocalTarget(50, -10, LinkMath.HkBaseSoulCapacity, 66));
        Assert.Equal(0, LinkMath.ComputeLocalTarget(10, -50, LinkMath.HkBaseSoulCapacity, 66));
        Assert.Equal(99, LinkMath.ComputeLocalTarget(120, 0, LinkMath.HkBaseSoulCapacity, 500));

        var data = new Dictionary<string, JToken>
        {
            ["source"] = "Hornet",
            ["uuid"] = "abc-123",
            ["time"] = 1700000000.5,
            ["value"] = new JObject { ["x"] = 30.0, ["y"] = 40.0, ["z"] = 0.0 },
        };

        bool ok = LinkMath.TryParseKnockbackPacket(
            new[] { LinkMath.KnockbackLinkTag },
            data,
            out float dx,
            out float dy,
            out string sender,
            out string? uuid,
            out string key);

        Assert.True(ok);
        Assert.Equal("Hornet", sender);
        Assert.Equal("abc-123", uuid);
        Assert.InRange(dx, 0.59f, 0.61f);
        Assert.InRange(dy, 0.79f, 0.81f);
        Assert.Contains("Hornet", key);
    }
}
