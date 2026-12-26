using System;
using System.Collections.Generic;
using BepInEx.Logging;
using HarmonyLib;
using HKSS.Core;
using HKSS.Unity;
using HutongGames.PlayMaker.Actions;
using SilksongRandomizer;
using SilksongRandomizer.Patches;
using UnityEngine;

namespace HKSS.Silksong;

/// <summary>
/// Runtime detection, check reporting, and map positions for Silksong extra checks.
/// Objects keep their normal vanilla behavior and also send their Archipelago check.
/// </summary>
internal static class SsExtraChecks
{
    private static ManualLogSource? _log;
    private static readonly HashSet<long> ActiveIds = new();
    private static readonly List<ExtraCheckEntry> ActiveEntries = new();
    private static bool _activeSynced;

    internal static void Install(Harmony harmony, ManualLogSource log)
    {
        _log = log;
        ApManager.OnConnected += _ => RefreshActiveChecks();
        ApManager.OnDisconnected += ClearActiveChecks;

        try
        {
            harmony.CreateClassProcessor(typeof(Patches)).Patch();
        }
        catch (Exception ex)
        {
            log.LogWarning($"[SS ExtraChecks] Failed to install hooks: {ex.Message}");
        }
    }

    internal static IReadOnlyList<ExtraCheckEntry> GetActiveChecks()
    {
        if (!_activeSynced)
            RefreshActiveChecks();
        if (_activeSynced)
            return ActiveEntries;

        SaveState? state = SaveState.Instance;
        if (state?.IsRoomBound != true)
            return Array.Empty<ExtraCheckEntry>();

        var savedEntries = new List<ExtraCheckEntry>();
        foreach (ExtraCheckEntry entry in ExtraChecksCatalog.SilksongEntries)
        {
            if (state.IsLocationInSeed(entry.Name))
                savedEntries.Add(entry);
        }
        return savedEntries;
    }

    internal static bool IsActive(long locationId)
    {
        if (!_activeSynced)
            RefreshActiveChecks();
        if (_activeSynced)
            return ActiveIds.Contains(locationId);

        SaveState? state = SaveState.Instance;
        return state?.IsRoomBound == true
            && ExtraChecksCatalog.TryGetById(locationId, out ExtraCheckEntry? entry)
            && entry?.Game == GameId.Silksong
            && state.IsLocationInSeed(entry.Name);
    }

    internal static bool IsChecked(ExtraCheckEntry entry)
    {
        var checkedLocations = ApManager.Instance?.Client?.Session?.Locations?.AllLocationsChecked;
        if (checkedLocations != null && checkedLocations.Contains(entry.Id))
            return true;

        SaveState? state = SaveState.Instance;
        if (state != null && state.IsLocationChecked(entry.Name))
            return true;

        IReadOnlyList<long> saved = HkssPlugin.State.GetCheckedLocations(GameId.Silksong);
        for (int i = 0; i < saved.Count; i++)
        {
            if (saved[i] == entry.Id)
                return true;
        }
        return false;
    }

    internal static IEnumerable<MapCheckPosition> Positions(SaveState? state, bool includeChecked)
    {
        IReadOnlyList<ExtraCheckEntry> active = GetActiveChecks();
        for (int i = 0; i < active.Count; i++)
        {
            ExtraCheckEntry entry = active[i];
            if (!includeChecked && IsChecked(entry))
                continue;
            if (state != null && !state.IsLocationInSeed(entry.Name))
                continue;

            bool roomCenter = entry.Kind is ExtraCheckKind.Grass or ExtraCheckKind.Bench or ExtraCheckKind.Door or ExtraCheckKind.Rope;
            yield return new MapCheckPosition(
                entry.Name,
                entry.Scene,
                roomCenter ? 0.5f : entry.X,
                roomCenter ? 0.5f : entry.Y,
                roomCenter ? 1f : Math.Max(1f, entry.SceneWidth),
                roomCenter ? 1f : Math.Max(1f, entry.SceneHeight),
                roomCenter ? MapMarkerPositionConfidence.RoomCenter : MapMarkerPositionConfidence.ExactUpstream
            );
        }
    }

    private static void ClearActiveChecks()
    {
        ActiveIds.Clear();
        ActiveEntries.Clear();
        _activeSynced = false;
    }

    private static void RefreshActiveChecks()
    {
        ActiveIds.Clear();
        ActiveEntries.Clear();

        ApClient? client = ApManager.Instance?.Client;
        var session = client?.Session;
        if (session?.Locations?.AllLocations == null)
        {
            _activeSynced = false;
            return;
        }

        foreach (long id in session.Locations.AllLocations)
        {
            if (ExtraChecksCatalog.TryGetById(id, out ExtraCheckEntry? entry)
                && entry != null
                && entry.Game == GameId.Silksong)
            {
                if (ActiveIds.Add(id))
                    ActiveEntries.Add(entry);
            }
        }
        _activeSynced = true;
        if (ActiveEntries.Count > 0)
        {
            _log?.LogInfo($"[SS ExtraChecks] Tracking {ActiveEntries.Count} extra checks in this seed.");
            CheckMapMarkerManager.RefreshCurrentMap();
        }
    }

    private static void TrySendCheck(ExtraCheckEntry? entry)
    {
        if (entry == null) return;
        if (!IsActive(entry.Id)) return;
        if (IsChecked(entry)) return;

        ApManager? ap = ApManager.Instance;
        if (ap == null) return;

        ap.ReportCheckById(entry.Id);
        SaveState.Instance?.CheckLocation(entry.Name);
        CheckMapMarkerManager.RefreshCurrentMap();
        _log?.LogInfo($"[SS ExtraChecks] Recorded {entry.Name} ({entry.Id}) in {entry.Scene}.");
    }

    internal static void ReportOpenedDoor(string scene, string key)
    {
        if (SaveState.Instance == null || GameManager.instance?.IsGameplayScene() != true) return;
        foreach (ExtraCheckEntry entry in ExtraChecksCatalog.GetForScene(GameId.Silksong, scene))
        {
            if (entry.Kind == ExtraCheckKind.Door && entry.KeyName == key)
                TrySendCheck(entry);
        }
    }

    internal static void ReportDivingBellRepaired()
    {
        const string scene = "Dock_12";
        if (GameManager.instance?.GetSceneNameString() != scene) return;

        foreach (ExtraCheckEntry entry in ExtraChecksCatalog.GetForScene(GameId.Silksong, scene))
        {
            if (entry.Kind == ExtraCheckKind.Door && entry.KeyName == "Diving Bell Key")
                TrySendCheck(entry);
        }
    }

    private static void HandleObjectTrigger(Component component, ExtraCheckKind kind)
    {
        if (component == null) return;

        GameObject go = component.gameObject;
        Vector3 pos = go.transform.position;
        ExtraCheckEntry? match = ExtraChecksCatalog.FindObjectCheck(
            GameId.Silksong,
            go.scene.name,
            kind,
            go.name,
            pos.x,
            pos.y);
        TrySendCheck(match);
    }

    private static void HandleGrassCut(Component component)
    {
        if (component == null) return;

        TrySendCheck(ExtraChecksCatalog.FindGrassCheck(GameId.Silksong, component.gameObject.scene.name));
    }

    private static ExtraCheckEntry? FindNativeLock(ItemReceptacle receptacle)
    {
        if (receptacle == null) return null;

        GameObject door = receptacle.gameObject;
        Vector3 position = door.transform.position;
        ExtraCheckEntry? entry = ExtraChecksCatalog.FindObjectCheck(
            GameId.Silksong, door.scene.name, ExtraCheckKind.Door, door.name, position.x, position.y);
        return string.Equals(entry?.ObjectName, door.name, StringComparison.Ordinal) ? entry : null;
    }

    private static void ReportPersistentSource(GameObject source)
    {
        if (source == null) return;

        foreach (ExtraCheckEntry entry in ExtraChecksCatalog.GetForScene(GameId.Silksong, source.scene.name))
        {
            if ((entry.Kind == ExtraCheckKind.Door && Array.IndexOf(entry.NativeObjects, source.name) >= 0)
                || (entry.Kind == ExtraCheckKind.Rope && entry.ObjectName == source.name))
                TrySendCheck(entry);
        }
    }

    private static class Patches
    {
        [HarmonyPatch(typeof(ItemReceptacle), "Awake")]
        [HarmonyPostfix]
        private static void OnDoorAwake(ItemReceptacle __instance)
        {
            ExtraCheckEntry? entry = FindNativeLock(__instance);
            if (entry != null)
                __instance.Unlocked += () => TrySendCheck(entry);
            else if (SeaOfSorrowContent.FindNativeLock(__instance) is string location)
                __instance.Unlocked += () => SeaOfSorrowContent.ReportNativeLock(location);
        }

        [HarmonyPatch(typeof(ItemReceptacle), "StartedActivated")]
        [HarmonyPostfix]
        private static void OnDoorLoadedOpen(ItemReceptacle __instance)
        {
            SimpleKeyDoorManager.ReportNativeDoorOpened(__instance);
            TrySendCheck(FindNativeLock(__instance));
            if (SeaOfSorrowContent.FindNativeLock(__instance) is string location)
                SeaOfSorrowContent.ReportNativeLock(location);
        }

        [HarmonyPatch(typeof(SetBoolValue), nameof(SetBoolValue.OnEnter))]
        [HarmonyPostfix]
        private static void OnSlabLockOpened(SetBoolValue __instance)
        {
            if (__instance.State?.Name == "Unlock Flash" && __instance.Fsm?.Name == "Control")
                ReportPersistentSource(__instance.Fsm.GameObject);
        }

        [HarmonyPatch(typeof(PersistentBoolItem), "TryGetValue")]
        [HarmonyPostfix]
        private static void OnRouteObjectLoaded(PersistentBoolItem __instance, PersistentItemData<bool> newItemData, bool __result)
        {
            if (__result && newItemData?.Value == true)
                ReportPersistentSource(__instance.gameObject);
        }

        [HarmonyPatch(typeof(PersistentBoolItem), "SaveValue")]
        [HarmonyPostfix]
        private static void OnRouteObjectSaved(PersistentBoolItem __instance)
        {
            if (__instance.ItemData?.Value == true)
                ReportPersistentSource(__instance.gameObject);
        }

        [HarmonyPatch(typeof(VinePlatform), "CutDown")]
        [HarmonyPostfix]
        private static void OnVineCut(VinePlatform __instance) => ReportPersistentSource(__instance.gameObject);

        [HarmonyPatch(typeof(SendEventByName), nameof(SendEventByName.OnEnter))]
        [HarmonyPostfix]
        private static void OnChainBroken(SendEventByName __instance)
        {
            GameObject? source = __instance.Fsm?.GameObject;
            if (source == null) return;

            if (source.name == "Chain Drop Platform" && __instance.State?.Name == "Break")
                ReportPersistentSource(source);
            else if (__instance.sendEvent?.Value == "BREAK" && source.scene.name == "Under_27"
                && __instance.Fsm?.Name == "Vine Cut" && __instance.State?.Name == "Hit"
                && Utils.GetHierarchyPath(source.transform) == "Floor Break Set/Fall_platform_barrel/Vine")
                ReportPersistentSource(source.transform.parent.gameObject);
        }

        [HarmonyPatch(typeof(Lever), nameof(Lever.SetActivated), typeof(bool))]
        [HarmonyPostfix]
        private static void OnLeverSetActivated(Lever __instance, bool fromStart)
        {
            try
            {
                if (__instance == null || fromStart) return;
                HandleObjectTrigger(__instance, ExtraCheckKind.Lever);
            }
            catch (Exception ex)
            {
                _log?.LogDebug($"[SS ExtraChecks] Lever hook error: {ex.Message}");
            }
        }

        [HarmonyPatch(typeof(Lever_tk2d), nameof(Lever_tk2d.Hit))]
        [HarmonyPostfix]
        private static void OnLeverTk2dHit(Lever_tk2d __instance, IHitResponder.HitResponse __result)
        {
            try
            {
                if (__instance is null || !__instance || __result.response == IHitResponder.Response.None) return;
                HandleObjectTrigger(__instance, ExtraCheckKind.Lever);
            }
            catch (Exception ex)
            {
                _log?.LogDebug($"[SS ExtraChecks] Lever_tk2d hook error: {ex.Message}");
            }
        }

        [HarmonyPatch(typeof(BridgeLever), "OpenBridge")]
        [HarmonyPrefix]
        private static void OnBridgeLeverOpen(BridgeLever __instance)
        {
            try
            {
                if (__instance == null) return;
                HandleObjectTrigger(__instance, ExtraCheckKind.Lever);
            }
            catch (Exception ex)
            {
                _log?.LogDebug($"[SS ExtraChecks] BridgeLever hook error: {ex.Message}");
            }
        }

        [HarmonyPatch(typeof(Breakable), nameof(Breakable.Break))]
        [HarmonyPostfix]
        private static void OnBreakableBreak(Breakable __instance)
        {
            try
            {
                if (__instance == null) return;
                HandleObjectTrigger(__instance, ExtraCheckKind.BreakableWall);
            }
            catch (Exception ex)
            {
                _log?.LogDebug($"[SS ExtraChecks] Breakable hook error: {ex.Message}");
            }
        }

        [HarmonyPatch(typeof(GrassCut), "DoCut")]
        [HarmonyPostfix]
        private static void OnGrassCut(GrassCut __instance)
        {
            try
            {
                if (__instance == null) return;
                HandleGrassCut(__instance);
            }
            catch (Exception ex)
            {
                _log?.LogDebug($"[SS ExtraChecks] GrassCut hook error: {ex.Message}");
            }
        }

        [HarmonyPatch(typeof(Grass), nameof(Grass.Hit))]
        [HarmonyPostfix]
        private static void OnGrassHit(Grass __instance, IHitResponder.HitResponse __result)
        {
            try
            {
                if (__instance is null || !__instance || __result.response == IHitResponder.Response.None) return;
                HandleGrassCut(__instance);
            }
            catch (Exception ex)
            {
                _log?.LogDebug($"[SS ExtraChecks] Grass hook error: {ex.Message}");
            }
        }
    }
}
