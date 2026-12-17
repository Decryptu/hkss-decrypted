// Based on BatAtVideoGames' Silksong Archipelago Randomizer, src/SilksongRandomizer/SeaOfSorrowContent.cs (MIT)
#nullable disable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace SilksongRandomizer
{
    /// <summary>
    /// Sea of Sorrow (Silksong 1.1) items and check sources, read from the
    /// sea_of_sorrow.json the world also uses. Story items, keys and quest
    /// rewards are not sources here, so the expansion's progression stays vanilla.
    /// </summary>
    internal static class SeaOfSorrowContent
    {
        private static readonly JObject Catalogue = Load();

        // Kinds the HKSS pool can hold. Crest, slot and fish rows stay unused until their checks exist.
        private static readonly HashSet<string> GrantableKinds =
            new HashSet<string>(StringComparer.Ordinal) { "tool", "relic", "flag", "collectable" };

        private static JObject Load()
        {
            using (Stream stream = typeof(SeaOfSorrowContent).Assembly.GetManifestResourceStream(
                       "SilksongRandomizer.SeaOfSorrow.json"))
            using (var reader = new StreamReader(stream))
                return JObject.Parse(reader.ReadToEnd());
        }

        private static IEnumerable<JObject> Rows(string key) => Catalogue[key].Children<JObject>();

        internal static IEnumerable<Item> Items() =>
            Rows("items")
                .Where(row => GrantableKinds.Contains((string)row["kind"]))
                .Select(row => new Item((string)row["name"], ItemType.SeaOfSorrow, () => Grant(row),
                    (bool?)row["repeatable"] == true));

        internal static IEnumerable<NativeShopLocation> ShopLocations() =>
            Rows("locations")
                .Where(row => (string)row["kind"] == "shop")
                .Select(row => new NativeShopLocation((string)row["shop_item"], (string)row["name"],
                    (string)row["flag"], ItemType.SeaOfSorrow));

        internal static IEnumerable<CollectibleSourceManifest.DirectPickupEntry> DirectPickups() =>
            Rows("locations")
                .Where(row => (string)row["kind"] == "pickup")
                .Select(row => new CollectibleSourceManifest.DirectPickupEntry((string)row["name"],
                    ItemType.SeaOfSorrow, (string)row["scene"], (string)row["native_item"],
                    (string)row["path"], (float)row["x"], (float)row["y"]));

        private static void Grant(JObject row)
        {
            string asset = (string)row["asset"];
            switch ((string)row["kind"])
            {
                case "tool":
                    ItemGrants.GrantTool(asset);
                    break;
                case "collectable":
                    ItemGrants.GrantCollectable(asset);
                    break;
                case "relic":
                    CollectableRelic relic = CollectableRelicManager.GetRelic(asset)
                        ?? throw new InvalidOperationException("Unknown relic asset: " + asset);
                    relic.Get(true);
                    break;
                case "flag":
                    PlayerData.instance.SetBool((string)row["flag"], true);
                    CollectableItemManager.IncrementVersion();
                    break;
                default:
                    throw new InvalidOperationException("Unsupported Sea of Sorrow item: " + row["name"]);
            }
        }
    }
}
