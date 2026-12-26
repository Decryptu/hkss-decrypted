// Based on BatAtVideoGames' Silksong Archipelago Randomizer, src/SilksongRandomizer/SeaOfSorrowContent.cs (MIT)
#nullable disable
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HarmonyLib;
using HutongGames.PlayMaker;
using HutongGames.PlayMaker.Actions;
using Newtonsoft.Json.Linq;
using SilksongRandomizer.Patches;
using UnityEngine;

namespace SilksongRandomizer
{
    internal static class SeaOfSorrowContent
    {
        internal const string SeafarerItem = "Progressive Seafarer Crest";
        private static readonly JObject Catalogue = Load();
        internal static readonly Dictionary<string, JObject> ItemsByName =
            Catalogue["items"].Children<JObject>().ToDictionary(row => (string)row["name"]);
        internal static readonly Dictionary<string, JObject> FishByAsset =
            Catalogue["fish"].Children<JObject>().ToDictionary(row => (string)row["asset"]);
        private static readonly Dictionary<string, string> FishIconAssets =
            FishByAsset.Values.SelectMany(row => new[] { "name", "location", "asset" }
                .Select(key => new KeyValuePair<string, string>((string)row[key], (string)row["asset"])))
                .ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, JObject> MansionRewards =
            LocationRows("reward").ToDictionary(row => (string)row["state"]);
        private static readonly JObject BrigLock = LocationRows("lock").Single(row => row["fsm"] != null);
        private static readonly Dictionary<string, Dictionary<string, string>> NativeLocks = LocationRows("lock")
            .Where(row => row["paths"] != null).GroupBy(row => (string)row["scene"])
            .ToDictionary(group => group.Key, group => group.SelectMany(row => row["paths"].Values<string>()
                .Select(path => (Path: path, Name: (string)row["name"])))
                .ToDictionary(lockSource => lockSource.Path, lockSource => lockSource.Name));
        private static readonly Dictionary<string, JObject> ShrinesByCrest =
            LocationRows("shrine").ToDictionary(row => (string)row["crest"]);
        [ThreadStatic] private static int grantDepth;
        internal static bool IsGranting => grantDepth > 0;

        private static JObject Load()
        {
            using (var reader = new StreamReader(typeof(SeaOfSorrowContent).Assembly.GetManifestResourceStream(
                "SilksongRandomizer.SeaOfSorrow.json")))
                return JObject.Parse(reader.ReadToEnd());
        }

        internal static IEnumerable<Item> Items() => ItemsByName.Values.Select(row => new Item(
            (string)row["name"], (ItemType)Enum.Parse(typeof(ItemType), (string)row["category"]),
            () => Grant(row), (bool?)row["repeatable"] == true));

        // HKSS check sources inside the expansion, listed in sea_of_sorrow.json by tools/export_sea_of_sorrow.py.
        private static IEnumerable<JObject> LocationRows(string kind) =>
            Catalogue["locations"].Children<JObject>().Where(row => (string)row["kind"] == kind);

        internal static IEnumerable<NativeShopLocation> ShopLocations() =>
            LocationRows("shop").Select(row => new NativeShopLocation((string)row["shop_item"], (string)row["name"],
                (string)row["flag"], ItemType.SeaOfSorrow));

        internal static IEnumerable<CollectibleSourceManifest.DirectPickupEntry> DirectPickups() =>
            LocationRows("pickup").Select(row => new CollectibleSourceManifest.DirectPickupEntry((string)row["name"],
                ItemType.SeaOfSorrow, (string)row["scene"], (string)row["native_item"], (string)row["path"],
                (float)row["x"], (float)row["y"]));

        // Room-centre map markers: each Bay check at its scene, each fish at its first fishing spot.
        internal static IEnumerable<MapCheckPosition> MapPositions()
        {
            foreach (JObject row in Catalogue["locations"].Children<JObject>())
                yield return new MapCheckPosition((string)row["name"], (string)row["scene"], .5f, .5f, 1f, 1f,
                    MapMarkerPositionConfidence.RoomCenter);
            JObject spots = Catalogue["fishing_spots"] as JObject;
            if (spots == null) yield break;
            foreach (JObject fish in FishByAsset.Values)
            {
                string scene = fish["catches"].Children<JObject>()
                    .Where(entry => (double)entry["weight"] > 0)
                    .SelectMany(entry => spots[(string)entry["group"]]?.Children<JObject>() ?? Enumerable.Empty<JObject>())
                    .Select(spot => (string)spot["scene"])
                    .FirstOrDefault();
                if (scene != null)
                    yield return new MapCheckPosition((string)fish["location"], scene, .5f, .5f, 1f, 1f,
                        MapMarkerPositionConfidence.RoomCenter);
            }
        }

        internal static IEnumerable<Location> FishLocations() => FishByAsset.Values.Select(row =>
            new Location((string)row["location"], ItemType.Fish, null));

        internal static IEnumerable<Location> RewardLocations() => MansionRewards.Values.Concat(LocationRows("lock"))
            .Concat(ShrinesByCrest.Values).Select(row =>
            new Location((string)row["name"], ItemType.SeaOfSorrow, null));

        internal static string FindNativeLock(ItemReceptacle door)
        {
            if (door == null || !NativeLocks.TryGetValue(door.gameObject.scene.name, out var paths)) return null;
            return paths.TryGetValue(Utils.GetHierarchyPath(door.transform), out string location) ? location : null;
        }

        internal static void ReportNativeLock(string location)
        {
            SaveState state = SaveState.Instance;
            if (state?.IsRoomBound == true && state.IsLocationInSeed(location))
                state.CheckLocation(location);
        }

        private static bool TryGetMansionReward(FsmStateAction action, out string location, string rewardState = null) =>
            TryGetCheck(action, MansionRewards.TryGetValue(rewardState ?? action.State?.Name ?? string.Empty, out JObject row)
                ? row : null, out location, rewardState == null ? null : action.State?.Name);

        private static bool MatchesCheck(FsmStateAction action, JObject row, string alternateState, string alternateObject) =>
            row != null && action.Fsm?.GameObject != null && action.Fsm.GameObject.scene.name == (string)row["scene"] &&
            (action.Fsm.GameObject.name == (string)row["object"] || action.Fsm.GameObject.name == alternateObject) &&
            action.Fsm.Name == (string)row["fsm"] && action.State?.Name == (alternateState ?? (string)row["state"]);

        private static bool TryGetCheck(FsmStateAction action, JObject row, out string location, string alternateState = null,
            string alternateObject = null)
        {
            location = null;
            SaveState state = SaveState.Instance;
            if (IsGranting || state?.IsRoomBound != true || !MatchesCheck(action, row, alternateState, alternateObject)) return false;

            location = (string)row["name"];
            return state.IsLocationInSeed(location) && state.IsLocationEnabled(location);
        }

        private const string ReturnShrine = "Crest Get Shrine Return";

        [HarmonyPatch(typeof(UnlockCrest), nameof(UnlockCrest.OnEnter))]
        private static class SeafarerBindReward
        {
            [HarmonyPrefix]
            private static bool Prefix(UnlockCrest __instance)
            {
                if (!(__instance.Crest?.Value is ToolCrest crest) || !ShrinesByCrest.TryGetValue(crest.name, out JObject row) ||
                    !TryGetCheck(__instance, row, out string location, alternateObject: ReturnShrine)) return true;
                SaveState.Instance.CheckLocation(location);
                __instance.Finish();
                return false;
            }
        }

        [HarmonyPatch(typeof(GetIsCrestUnlocked), nameof(GetIsCrestUnlocked.IsTrue), MethodType.Getter)]
        private static class SeafarerShrineAvailability
        {
            [HarmonyPostfix]
            private static void Postfix(GetIsCrestUnlocked __instance, ref bool __result)
            {
                if (!(__instance.Crest?.Value is ToolCrest crest) || !ShrinesByCrest.TryGetValue(crest.name, out JObject row)) return;
                if (TryGetCheck(__instance, row, out string location, "Check Unlocked", ReturnShrine))
                    __result = SaveState.Instance.IsLocationChecked(location);
                else if (__result && IsNativeSeafarer(crest, SaveState.Instance) &&
                         MatchesCheck(__instance, row, "Check Unlocked", ReturnShrine))
                    __result = PlayerData.instance?.GetBool((string)row["progress_flag"]) == true;
            }
        }

        [HarmonyPatch(typeof(CollectableItemTakeV2), "DoAction")]
        private static class BrigOpened
        {
            [HarmonyPostfix]
            private static void Postfix(CollectableItemTakeV2 __instance, CollectableItem item)
            {
                if (item?.name == "Fort Cell Key" && PlayerData.instance?.BoatbugReturned == true &&
                    TryGetCheck(__instance, BrigLock, out string location))
                    SaveState.Instance.CheckLocation(location);
            }
        }

        [HarmonyPatch(typeof(SetToolUnlocked), nameof(SetToolUnlocked.OnEnter))]
        private static class MansionLinecasterReward
        {
            [HarmonyPrefix]
            private static bool Prefix(SetToolUnlocked __instance)
            {
                if (__instance.State?.Name != "Get Linecaster" || !TryGetMansionReward(__instance, out string location)) return true;
                SaveState.Instance.CheckLocation(location);
                __instance.Finish();
                return false;
            }
        }

        [HarmonyPatch(typeof(SavedItemGetV2), nameof(SavedItemGetV2.OnEnter))]
        private static class MansionBoardReward
        {
            [HarmonyPrefix]
            private static bool Prefix(SavedItemGetV2 __instance)
            {
                if (!TryGetMansionReward(__instance, out string location)) return true;
                SaveState.Instance.CheckLocation(location);
                __instance.Finish();
                return false;
            }
        }

        [HarmonyPatch(typeof(PlayerDataBoolTest), nameof(PlayerDataBoolTest.OnEnter))]
        private static class MansionLavaLureClaimed
        {
            [HarmonyPrefix]
            private static bool Prefix(PlayerDataBoolTest __instance)
            {
                if (__instance.boolName?.Value != "hasLavaLure" || __instance.State?.Name != "Give Lure" ||
                    !TryGetMansionReward(__instance, out string location, "Lure Reward")) return true;
                // This conversation tests whether the reward was claimed. The lure's flag still
                // determines which bait Hornet can use, including a lure received before this check.
                __instance.Fsm.Event(SaveState.Instance.IsLocationChecked(location) ? __instance.isTrue : __instance.isFalse);
                __instance.Finish();
                return false;
            }
        }

        private static void Grant(JObject row)
        {
            grantDepth++;
            try
            {
                string asset = (string)row["asset"];
                switch ((string)row["kind"])
                {
                    case "crest": GrantSeafarer(); break;
                    case "tool": ItemGrants.GrantTool(asset); break;
                    case "collectable": GrantCollectable(row); break;
                    case "relic": ItemGrants.GrantRelic(asset); break;
                    case "flag":
                        PlayerData.instance.SetBool((string)row["flag"], true);
                        CollectableItemManager.IncrementVersion();
                        ToolItemManager.SendEquippedChangedEvent(true);
                        break;
                    case "slot":
                        SynchronizeSeafarerSlots((string)row["name"]);
                        break;
                    default: throw new InvalidOperationException("Unknown Sea of Sorrow item: " + row["name"]);
                }
            }
            finally { grantDepth--; }
        }

        private static void GrantCollectable(JObject row)
        {
            string flag = (string)row["source_flag"];
            if (string.IsNullOrEmpty(flag))
            {
                ItemGrants.GrantCollectable((string)row["asset"]);
                return;
            }
            bool collected = PlayerData.instance.GetBool(flag);
            try
            {
                PlayerData.instance.SetBool(flag, false);
                ItemGrants.GrantCollectable((string)row["asset"]);
            }
            finally { PlayerData.instance.SetBool(flag, collected); }
        }

        private static void GrantSeafarer()
        {
            SaveState state = SaveState.Instance ?? throw new InvalidOperationException("No randomizer save.");
            int level = Math.Min(2, state.GetReceivedItemCount(SeafarerItem) + 1);
            ToolCrest crest = ToolItemManager.GetCrestByName(level == 1 ? "Seafarer" : "Seafarer_v2");
            if (crest == null) throw new InvalidOperationException("Seafarer crest is not ready.");
            bool bypass = ToolPatches.canCrestBeUnlockedByRandomizer;
            ToolPatches.canCrestBeUnlockedByRandomizer = true;
            try
            {
                crest.Unlock();
                SynchronizeSeafarerSlots(null);
                if (level == 1 || IsSeafarer(PlayerData.instance.CurrentCrestID))
                {
                    if (!Utils.ForceCrest(crest.name)) throw new InvalidOperationException("Could not equip Seafarer.");
                }
                ToolPatches.RemoveUnreceivedSilkspearFromCrests();
            }
            finally { ToolPatches.canCrestBeUnlockedByRandomizer = bypass; }
        }

        internal static bool IsSeafarer(string name) => name == "Seafarer" || name == "Seafarer_v2";

        internal static bool IsNativeSeafarer(ToolCrest crest, SaveState state) =>
            state?.IsRoomBound == true && state.includeSeaOfSorrow && IsSeafarer(crest.name) &&
            !state.IsLocationInSeed(CrestNames.GetLocationNameFromInternal(crest.name));

        private static bool HoldSlot(InventoryToolCrestSlot slot) =>
            SaveState.Instance?.IsRoomBound == true && SaveState.Instance.IsRandomized(ItemType.CrestSlot) &&
            slot?.Crest?.CrestData != null && IsSeafarer(slot.Crest.CrestData.name) && slot.SlotInfo.IsLocked;

        [HarmonyPatch(typeof(InventoryItemToolManager), "get_CanUnlockSlot")]
        private static class ExtraSlotPrompt
        {
            [HarmonyPostfix]
            private static void Postfix(InventoryItemToolManager __instance, ref bool __result)
            {
                if (HoldSlot(__instance.CurrentSelected as InventoryToolCrestSlot)) __result = false;
            }
        }

        [HarmonyPatch(typeof(InventoryToolCrestSlot), "UnlockHoldRoutine")]
        private static class ExtraSlotUnlock
        {
            [HarmonyPrefix]
            private static bool Prefix(InventoryToolCrestSlot __instance, ref IEnumerator __result)
            {
                if (!HoldSlot(__instance)) return true;
                __result = NoUnlock();
                return false;
            }

            private static IEnumerator NoUnlock() { yield break; }
        }

        internal static bool IsPreparedRelic(string asset) => ItemsByName.Values.Any(
            row => (string)row["kind"] == "relic" && (string)row["asset"] == asset);

        private static void SynchronizeSeafarerSlots(string incoming)
        {
            foreach (string name in new[] { "Seafarer", "Seafarer_v2" })
            {
                ToolCrest crest = ToolItemManager.GetCrestByName(name);
                if (crest == null) throw new InvalidOperationException("Seafarer crest is not ready.");
                var data = crest.SaveData;
                if (!data.IsUnlocked || data.Slots == null) continue;
                foreach (JObject row in ItemsByName.Values.Where(row => (string)row["kind"] == "slot"))
                {
                    string itemName = (string)row["name"];
                    if (itemName != incoming && !SaveState.Instance.receivedItems.Contains(itemName)) continue;
                    int slot = (int)row["slot"];
                    var slotData = data.Slots[slot];
                    slotData.IsUnlocked = true;
                    data.Slots[slot] = slotData;
                }
                crest.SaveData = data;
            }
            ToolItemManager.SendEquippedChangedEvent(true);
        }

        internal static Sprite GetIcon(string name)
        {
            if (name == "Seafarer Bind") return ToolItemManager.GetCrestByName("Seafarer")?.CrestSilhouette;
            if (FishIconAssets.TryGetValue(name, out string fishAsset))
                return CollectableItemManager.GetItemByName(fishAsset)?.GetIcon(CollectableItem.ReadSource.GetPopup);
            if (!ItemsByName.TryGetValue(name, out JObject row)) return null;
            string asset = (string)row["asset"];
            switch ((string)row["kind"])
            {
                case "crest": return ToolItemManager.GetCrestByName("Seafarer")?.CrestSilhouette;
                case "tool": return ToolItemManager.GetToolByName(asset)?.InventorySpriteBase;
                case "collectable": return CollectableItemManager.GetItemByName(asset)?.GetIcon(CollectableItem.ReadSource.GetPopup);
                case "relic": return CollectableRelicManager.GetRelic(asset)?.GetPopupIcon();
                case "flag": return string.IsNullOrEmpty(asset) ? null : Utils.FindToolScriptableObject<PlayerDataCollectable>(asset)?.GetPopupIcon();
                default: return null;
            }
        }

        [HarmonyPatch(typeof(CollectableItem), nameof(CollectableItem.Collect))]
        private static class FirstFish
        {
            private static void Prefix(CollectableItem __instance, out int __state) =>
                __state = __instance is CollectableItemReelbug ? __instance.CollectedAmount : -1;

            private static void Postfix(CollectableItem __instance, int __state)
            {
                SaveState state = SaveState.Instance;
                if (__state < 0 || IsGranting || state?.IsRoomBound != true || !state.fishSanity ||
                    __instance.CollectedAmount <= __state || !FishByAsset.TryGetValue(__instance.name, out JObject row)) return;
                string location = (string)row["location"];
                if (state.IsLocationInSeed(location) && state.IsLocationEnabled(location)) state.CheckLocation(location);
            }
        }
    }
}
