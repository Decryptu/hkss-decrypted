using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Logging;
using GlobalEnums;
using HarmonyLib;
using HKSS.Core;
using HKSS.Unity;
using HutongGames.PlayMaker.Actions;
using UnityEngine;

namespace HKSS.HollowKnight;

/// <summary>
/// Runtime detection and check reporting for Hollow Knight extra checks.
/// Objects keep their normal vanilla behavior and also send their Archipelago check.
/// </summary>
internal static class HkExtraChecks
{
    private static ManualLogSource? _log;
    private static readonly HashSet<long> ActiveIds = new();
    private static readonly List<ExtraCheckEntry> ActiveEntries = new();
    private static readonly List<ExtraCheckEntry> ActivePantheons = new();
    private static readonly Dictionary<string, ExtraCheckEntry> ActiveCompletionFields = new(StringComparer.Ordinal);
    private static readonly Dictionary<(string Scene, string Object), ExtraCheckEntry> ActivePersistentCompletions = new();
    private static readonly Dictionary<(string Scene, string Object), ExtraCheckEntry> ActiveCombatSouls = new();
    private static readonly Dictionary<(string Scene, string Object), ExtraCheckEntry> ActiveNpcSouls = new();
    private static float _nextSoulNotice;
    private static bool _activeSynced;

    internal static void Install(Harmony harmony, ManualLogSource log)
    {
        _log = log;
        ApManager.OnConnected += _ =>
        {
            RefreshActiveChecks();
            if (AutoLoad.IsReady)
                ScanNativeCompletion();
        };
        ItemChanger.Events.OnEnterGame += ScanNativeCompletion;
        UnityEngine.SceneManagement.SceneManager.activeSceneChanged += (_, _) =>
        {
            if (AutoLoad.IsReady)
                ScanNativeCompletion();
        };

        try
        {
            harmony.CreateClassProcessor(typeof(Patches)).Patch();
        }
        catch (Exception ex)
        {
            log.LogWarning($"[HK ExtraChecks] Failed to install hooks: {ex.Message}");
        }
    }

    internal static IReadOnlyList<ExtraCheckEntry> GetActiveChecks()
    {
        if (!_activeSynced)
            RefreshActiveChecks();
        return ActiveEntries;
    }

    internal static bool IsActive(long locationId)
    {
        if (!_activeSynced)
            RefreshActiveChecks();
        return ActiveIds.Contains(locationId);
    }

    internal static bool IsChecked(long locationId)
    {
        var checkedLocations = ApManager.Instance?.Client?.Session?.Locations?.AllLocationsChecked;
        if (checkedLocations != null && checkedLocations.Contains(locationId))
            return true;

        IReadOnlyList<long> saved = HkssPlugin.State.GetCheckedLocations(GameId.HollowKnight);
        for (int i = 0; i < saved.Count; i++)
        {
            if (saved[i] == locationId)
                return true;
        }
        return false;
    }

    private static void RefreshActiveChecks()
    {
        ActiveIds.Clear();
        ActiveEntries.Clear();
        ActivePantheons.Clear();
        ActiveCompletionFields.Clear();
        ActivePersistentCompletions.Clear();
        ActiveCombatSouls.Clear();
        ActiveNpcSouls.Clear();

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
                && entry.Game == GameId.HollowKnight)
            {
                if (!ActiveIds.Add(id))
                    continue;
                ActiveEntries.Add(entry);
                if (entry.Kind == ExtraCheckKind.Pantheon)
                    ActivePantheons.Add(entry);
                if (!string.IsNullOrEmpty(entry.CompletionField))
                    ActiveCompletionFields[entry.CompletionField] = entry;
                if (!string.IsNullOrEmpty(entry.CompletionObject))
                    ActivePersistentCompletions[(entry.CompletionScene, entry.CompletionObject)] = entry;
                if (entry.Kind == ExtraCheckKind.Enemy || (entry.Kind == ExtraCheckKind.Boss && client?.HkBossSoulsEnabled == true))
                {
                    foreach (string name in entry.NativeObjects)
                        ActiveCombatSouls[(entry.Scene, name)] = entry;
                }
                if (entry.Kind == ExtraCheckKind.Npc)
                {
                    foreach (string name in entry.NativeObjects)
                        ActiveNpcSouls[(entry.Scene, name)] = entry;
                }
            }
        }
        _activeSynced = true;
        if (ActiveEntries.Count > 0)
        {
            _log?.LogInfo($"[HK ExtraChecks] Tracking {ActiveEntries.Count} extra checks in this seed.");
            HkCheckMap.MarkDirty();
        }
    }

    private static void ScanNativeCompletion()
    {
        if (!_activeSynced)
            RefreshActiveChecks();
        PlayerData? player = PlayerData.instance;
        if (player == null)
            return;

        foreach (ExtraCheckEntry entry in ActiveCompletionFields.Values)
        {
            if (IsNativeCheckComplete(player, entry))
                TrySendCheck(entry);
        }
        if (SceneData.instance is SceneData sceneData)
        {
            foreach (var pair in ActivePersistentCompletions)
            {
                if (sceneData.FindMyState(new PersistentBoolData { sceneName = pair.Key.Scene, id = pair.Key.Object })?.activated == true)
                    TrySendCheck(pair.Value);
            }
        }

        foreach (ExtraCheckEntry entry in ActivePantheons)
        {
            bool complete = entry.PantheonTier switch
            {
                1 => player.bossDoorStateTier1.completed,
                2 => player.bossDoorStateTier2.completed,
                3 => player.bossDoorStateTier3.completed,
                4 => player.bossDoorStateTier4.completed,
                5 => player.bossDoorStateTier5.completed,
                _ => false,
            };
            if (complete)
                TrySendCheck(entry);
        }
    }

    private static bool IsNativeCheckComplete(PlayerData player, ExtraCheckEntry entry) =>
        entry.Kind == ExtraCheckKind.Statue && !entry.CompletionIsBool
            ? StatueComplete(player.GetVariable<BossStatue.Completion>(entry.CompletionField))
            : entry.CompletionIsCounter
                ? player.GetInt(entry.CompletionField) > 0
                : player.GetBool(entry.CompletionField);

    private static bool StatueComplete(BossStatue.Completion completion) =>
        completion.completedTier1 || completion.completedTier2 || completion.completedTier3;

    private static void ReportCompletionField(string field)
    {
        if (_activeSynced && ActiveCompletionFields.TryGetValue(field, out ExtraCheckEntry? entry)
            && PlayerData.instance is PlayerData player && IsNativeCheckComplete(player, entry))
            TrySendCheck(entry);
    }

    private static void TrySendCheck(ExtraCheckEntry? entry)
    {
        if (entry == null) return;
        if (!IsActive(entry.Id)) return;
        if (IsChecked(entry.Id)) return;

        ApManager? ap = ApManager.Instance;
        if (ap == null) return;

        ap.ReportCheckById(entry.Id);
        HkCheckMap.MarkDirty();
        _log?.LogInfo($"[HK ExtraChecks] Sent {entry.Name} ({entry.Id}) in {entry.Scene}.");
    }

    private static void HandlePersistentBool(string sceneName, string objectName, float x, float y, bool hasPosition)
    {
        if (string.IsNullOrEmpty(sceneName) || string.IsNullOrEmpty(objectName)) return;
        if (!_activeSynced) RefreshActiveChecks();
        if (ActivePersistentCompletions.TryGetValue((sceneName, objectName), out ExtraCheckEntry? completion))
            TrySendCheck(completion);
        if (ActiveIds.Count == 0) return;

        ExtraCheckEntry? match = null;
        if (hasPosition)
        {
            match = ExtraChecksCatalog.FindObjectCheck(GameId.HollowKnight, sceneName, ExtraCheckKind.Lever, objectName, x, y)
                ?? ExtraChecksCatalog.FindObjectCheck(GameId.HollowKnight, sceneName, ExtraCheckKind.BreakableWall, objectName, x, y);
        }
        else
        {
            // SceneData.SaveMyState does not carry world coordinates; match uniquely by scene + object name.
            foreach (ExtraCheckEntry c in ExtraChecksCatalog.GetForScene(GameId.HollowKnight, sceneName))
            {
                if ((c.Kind == ExtraCheckKind.Lever || c.Kind == ExtraCheckKind.BreakableWall)
                    && string.Equals(c.ObjectName, objectName, StringComparison.OrdinalIgnoreCase)
                    && IsActive(c.Id)
                    && !IsChecked(c.Id))
                {
                    match = c;
                    break;
                }
            }
        }
        TrySendCheck(match);
    }

    private static void HandleGrassCut(string? sceneName)
    {
        if (string.IsNullOrEmpty(sceneName)) return;
        if (!_activeSynced) RefreshActiveChecks();
        if (ActiveIds.Count == 0) return;

        TrySendCheck(ExtraChecksCatalog.FindGrassCheck(GameId.HollowKnight, sceneName!));
    }

    private static void ShowSoulNotice(ExtraCheckEntry entry, string action)
    {
        if (Time.unscaledTime < _nextSoulNotice) return;
        _nextSoulNotice = Time.unscaledTime + 1.5f;
        string name = entry.Name.Substring(entry.Name.IndexOf(": ", StringComparison.Ordinal) + 2);
        ApManager.Instance?.PushToast($"Find the Soul of {name} to {action}.", ToastKind.Info);
    }

    private static class Patches
    {
        [HarmonyPatch(typeof(SendEventByName), nameof(SendEventByName.OnEnter))]
        [HarmonyPostfix]
        private static void OnGrimmDefeated(SendEventByName __instance)
        {
            if (__instance.sendEvent?.Value != "GRIMM DEFEATED"
                || __instance.State?.Name != "Send NPC Event"
                || __instance.Fsm?.Name != "Control"
                || __instance.Fsm.GameObject.name != "Grimm Boss"
                || __instance.Fsm.GameObject.scene.name != "Grimm_Main_Tent_boss")
                return;

            if (!_activeSynced) RefreshActiveChecks();
            if (ActiveCompletionFields.TryGetValue("killedGrimm", out ExtraCheckEntry? entry))
                TrySendCheck(entry);
        }
        [HarmonyPatch(typeof(HealthManager), nameof(HealthManager.Hit))]
        [HarmonyPrefix]
        private static bool AllowSoulEnemyHit(HealthManager __instance) => CanDamageSoulEnemy(__instance);

        [HarmonyPatch(typeof(HealthManager), nameof(HealthManager.ApplyExtraDamage))]
        [HarmonyPrefix]
        private static bool AllowSoulEnemyExtraDamage(HealthManager __instance) => CanDamageSoulEnemy(__instance);

        private static bool CanDamageSoulEnemy(HealthManager enemy)
        {
            if (ActiveCombatSouls.Count == 0 || enemy == null ||
                !ActiveCombatSouls.TryGetValue((enemy.gameObject.scene.name, enemy.gameObject.name), out ExtraCheckEntry? entry) ||
                SealGuard.HasKeyForDisplay(entry.SoulId)) return true;

            ShowSoulNotice(entry, "challenge this encounter");
            return false;
        }

        [HarmonyPatch(typeof(BoolTest), nameof(BoolTest.OnEnter))]
        [HarmonyPrefix]
        private static bool AllowSoulNpcTalk(BoolTest __instance)
        {
            if (ActiveNpcSouls.Count == 0 || __instance.Fsm?.GameObject == null || __instance.Fsm.Name != "npc_control" ||
                __instance.State?.Name != "Can Talk?" || __instance.boolVariable?.Name != "Talk Allowed" ||
                !ActiveNpcSouls.TryGetValue((__instance.Fsm.GameObject.scene.name, __instance.Fsm.GameObject.name), out ExtraCheckEntry? entry) ||
                SealGuard.HasKeyForDisplay(entry.SoulId)) return true;

            ShowSoulNotice(entry, "start this conversation");
            __instance.Fsm.Event(__instance.isFalse);
            __instance.Finish();
            return false;
        }

        [HarmonyPatch(typeof(HealthManager), nameof(HealthManager.Die), typeof(float?), typeof(AttackTypes), typeof(bool))]
        [HarmonyPrefix]
        private static bool TrackSoulEnemyDeath(HealthManager __instance, out ExtraCheckEntry? __state)
        {
            __state = null;
            if (ActiveCombatSouls.Count == 0 || __instance == null || __instance.GetIsDead() ||
                !ActiveCombatSouls.TryGetValue((__instance.gameObject.scene.name, __instance.gameObject.name), out ExtraCheckEntry? entry))
                return true;
            if (!SealGuard.HasKeyForDisplay(entry.SoulId)) return false;
            if (entry.Kind == ExtraCheckKind.Enemy) __state = entry;
            return true;
        }

        [HarmonyPatch(typeof(HealthManager), nameof(HealthManager.Die), typeof(float?), typeof(AttackTypes), typeof(bool))]
        [HarmonyPostfix]
        private static void ReportSoulEnemyDeath(HealthManager __instance, ExtraCheckEntry? __state)
        {
            if (__state != null && __instance.GetIsDead() && SealGuard.HasKeyForDisplay(__state.SoulId))
                TrySendCheck(__state);
        }

        [HarmonyPatch(typeof(BossSequenceController), "FinishLastBossScene")]
        [HarmonyPostfix]
        private static void OnPantheonComplete() => ScanNativeCompletion();

        [HarmonyPatch(typeof(PlayerData), nameof(PlayerData.SetBool), typeof(string), typeof(bool))]
        [HarmonyPostfix]
        private static void OnVictoryBool(string __0, bool __1)
        {
            if (__1 && AutoLoad.IsReady)
                ReportCompletionField(__0);
        }

        [HarmonyPatch(typeof(PlayerData), nameof(PlayerData.SetInt), typeof(string), typeof(int))]
        [HarmonyPostfix]
        private static void OnVictoryCounter(string __0, int __1)
        {
            if (__1 > 0 && AutoLoad.IsReady)
                ReportCompletionField(__0);
        }

        [HarmonyPatch(typeof(PersistentBoolItem), nameof(PersistentBoolItem.SaveState))]
        [HarmonyPostfix]
        private static void OnPersistentBoolSave(PersistentBoolItem __instance)
        {
            try
            {
                if (__instance == null || __instance.persistentBoolData == null || !__instance.persistentBoolData.activated)
                    return;
                string scene = !string.IsNullOrEmpty(__instance.persistentBoolData.sceneName)
                    ? __instance.persistentBoolData.sceneName
                    : __instance.gameObject.scene.name;
                string objName = !string.IsNullOrEmpty(__instance.persistentBoolData.id)
                    ? __instance.persistentBoolData.id
                    : __instance.gameObject.name;
                Vector3 pos = __instance.transform.position;
                HandlePersistentBool(scene, objName, pos.x, pos.y, hasPosition: true);
            }
            catch (Exception ex)
            {
                _log?.LogDebug($"[HK ExtraChecks] PersistentBoolItem hook error: {ex.Message}");
            }
        }

        [HarmonyPatch(typeof(SceneData), nameof(SceneData.SaveMyState), typeof(PersistentBoolData))]
        [HarmonyPostfix]
        private static void OnSceneDataSaveBool(PersistentBoolData persistentBoolData)
        {
            try
            {
                if (persistentBoolData == null || !persistentBoolData.activated)
                    return;
                HandlePersistentBool(persistentBoolData.sceneName, persistentBoolData.id, 0f, 0f, hasPosition: false);
            }
            catch (Exception ex)
            {
                _log?.LogDebug($"[HK ExtraChecks] SceneData hook error: {ex.Message}");
            }
        }

        [HarmonyPatch(typeof(BridgeLever), "OpenBridge")]
        [HarmonyPrefix]
        private static void OnBridgeLeverOpen(BridgeLever __instance)
        {
            try
            {
                if (__instance == null) return;
                Vector3 pos = __instance.transform.position;
                HandlePersistentBool(__instance.gameObject.scene.name, __instance.gameObject.name, pos.x, pos.y, hasPosition: true);
            }
            catch (Exception ex)
            {
                _log?.LogDebug($"[HK ExtraChecks] BridgeLever hook error: {ex.Message}");
            }
        }

        [HarmonyPatch(typeof(GrassCut), "OnTriggerEnter2D")]
        [HarmonyPostfix]
        private static void OnGrassCutTrigger(GrassCut __instance, Collider2D collision)
        {
            try
            {
                if (__instance == null || collision == null || !GrassCut.ShouldCut(collision))
                    return;
                HandleGrassCut(__instance.gameObject.scene.name);
            }
            catch (Exception ex)
            {
                _log?.LogDebug($"[HK ExtraChecks] GrassCut hook error: {ex.Message}");
            }
        }

        [HarmonyPatch(typeof(Grass), nameof(Grass.Hit))]
        [HarmonyPostfix]
        private static void OnGrassHit(Grass __instance, HitInstance damageInstance)
        {
            try
            {
                if (__instance == null || damageInstance.DamageDealt <= 0)
                    return;
                HandleGrassCut(__instance.gameObject.scene.name);
            }
            catch (Exception ex)
            {
                _log?.LogDebug($"[HK ExtraChecks] Grass hook error: {ex.Message}");
            }
        }

        [HarmonyPatch(typeof(TownGrass), "OnTriggerEnter2D")]
        [HarmonyPostfix]
        private static void OnTownGrassTrigger(TownGrass __instance, Collider2D collision)
        {
            try
            {
                if (__instance == null || collision == null || !GrassCut.ShouldCut(collision))
                    return;
                HandleGrassCut(__instance.gameObject.scene.name);
            }
            catch (Exception ex)
            {
                _log?.LogDebug($"[HK ExtraChecks] TownGrass hook error: {ex.Message}");
            }
        }
    }
}
