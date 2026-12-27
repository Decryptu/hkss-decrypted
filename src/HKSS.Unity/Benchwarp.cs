using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using GlobalEnums;
using HKSS.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace HKSS.Unity;

/// <summary>
/// Unified bench discovery tracker and Benchwarp manager for both Hollow Knight and Silksong.
/// - F7 toggles the Benchwarp panel.
/// - F8 warps immediately to the last rested bench.
/// - On the map, the bench under the pointer warps with F7 (see <see cref="MapBenchPicker"/>).
/// - Persists discovered benches per run in <c>saves/&lt;game&gt;/benches.json</c>.
/// </summary>
internal sealed class Benchwarp : MonoBehaviour
{
    internal static Benchwarp? Instance { get; private set; }
    internal static bool IsPanelOpen { get; private set; }
    internal static event Action<BenchEntry>? OnBenchDiscovered;

    private BenchStore _store = null!;
    private string _savePath = string.Empty;
    private bool _warping;
    private bool _mapWarpPending;
    private const float MapCloseDelay = 0.35f;
    private const float MapCloseTimeout = 3f;
    private bool _panelOpen;
    private float _nextPollTime;
    private string _lastObservedKey = string.Empty;
    private string _searchFilter = string.Empty;
    private Vector2 _scrollPos;

    internal BenchStore Store => _store;
    internal bool IsWarping => _warping;

    private void Awake()
    {
        Instance = this;
        _store = new BenchStore(HkssPlugin.ThisGame);
        _savePath = Path.Combine(HkssPlugin.Run.SaveDir, "benches.json");
        try
        {
            _store.LoadFromFile(_savePath);
            if (_store.Count > 0)
            {
                HkssPlugin.Log.LogInfo($"[Benchwarp] Loaded {_store.Count} discovered bench(es).");
            }
        }
        catch (Exception ex)
        {
            HkssPlugin.Log.LogWarning($"[Benchwarp] Failed to load benches.json: {ex.Message}");
        }
    }

    private void OnDestroy()
    {
        SetPanelOpen(false);
        if (Instance == this) Instance = null;
    }

    private void Update()
    {
        if (DoubleSteelSoul.IsOverlayVisible)
        {
            if (_panelOpen) SetPanelOpen(false);
            return;
        }

        PollCurrentBench();

        Keyboard? kb = Keyboard.current;
        if (kb != null)
        {
            if (PlayerOptions.Pressed(Shortcut.Benchwarp))
            {
                if (!_panelOpen && MapBenchPicker.Hovered is BenchEntry aimed)
                    TryWarpFromMap(aimed);
                else
                    SetPanelOpen(!_panelOpen);
            }
            else if (PlayerOptions.Pressed(Shortcut.LastBench) && !ApOverlay.IsPanelOpen && !_panelOpen)
            {
                TryWarpToLastBench();
            }
            else if (_panelOpen && PlayerOptions.Capturing == null && !PlayerOptions.CapturedThisFrame && kb.escapeKey.wasPressedThisFrame)
            {
                SetPanelOpen(false);
            }
        }
    }

    internal void SetPanelOpen(bool open)
    {
        if (_panelOpen == open) return;
        _panelOpen = open;
        IsPanelOpen = open;
        OverlayCursor.SetOpen(OverlayCursor.Panel.Benchwarp, open);
    }

    internal int MergeExternalBenches(IEnumerable<BenchEntry> benches)
    {
        int added = _store.Merge(benches);
        if (added > 0)
        {
            SaveBenches();
            HkssPlugin.Log.LogInfo($"[Benchwarp] Synced {added} remote bench(es).");
        }
        return added;
    }

    private void PollCurrentBench()
    {
        if (Time.unscaledTime < _nextPollTime) return;
        _nextPollTime = Time.unscaledTime + 0.5f;

        GameManager? gm = GameManager._instance;
        PlayerData? pd = PlayerData.instance;
        if (gm == null || pd == null || !gm.IsGameplayScene()) return;

        string scene = pd.respawnScene ?? string.Empty;
        string marker = pd.respawnMarkerName ?? string.Empty;
        int respawnType = pd.respawnType;

        if (string.IsNullOrWhiteSpace(scene) || string.IsNullOrWhiteSpace(marker)) return;
        if (BenchCatalog.IsIgnoredMarker(scene, marker)) return;

        // Only record genuine bench respawns (atBench == true or respawnType == 1).
        if (!pd.atBench && respawnType != 1) return;

        if (pd.atBench && string.Equals(scene, gm.GetSceneNameString(), StringComparison.OrdinalIgnoreCase))
            BenchWarpPasses.ReportRest(scene, marker);
        string key = BenchEntry.BuildKey(scene, marker);
        if (string.Equals(key, _lastObservedKey, StringComparison.Ordinal)) return;
        _lastObservedKey = key;

        string mapZoneName = pd.mapZone.ToString();
        bool added = _store.RecordBench(scene, marker, respawnType: 1, mapZoneName: mapZoneName, setAsLast: true);
        SaveBenches();

        if (added && _store.LastBench != null)
        {
            HkssPlugin.Log.LogInfo($"[Benchwarp] Discovered bench: {_store.LastBench.AreaName} — {_store.LastBench.DisplayName} ({scene}/{marker}).");
            OnBenchDiscovered?.Invoke(_store.LastBench);
        }
    }

    private void SaveBenches()
    {
        try
        {
            _store.SaveToFile(_savePath);
        }
        catch (Exception ex)
        {
            HkssPlugin.Log.LogWarning($"[Benchwarp] Failed to save benches.json: {ex.Message}");
        }
    }

    internal bool TryWarpToLastBench()
    {
        PlayerData? pd = PlayerData.instance;
        if (pd != null
            && !string.IsNullOrWhiteSpace(pd.respawnScene)
            && !string.IsNullOrWhiteSpace(pd.respawnMarkerName)
            && !BenchCatalog.IsIgnoredMarker(pd.respawnScene, pd.respawnMarkerName))
        {
            var current = new BenchEntry
            {
                SceneName = pd.respawnScene,
                MarkerName = pd.respawnMarkerName,
                RespawnType = Math.Max(pd.respawnType, 0),
                DisplayName = "Last Bench",
            };
            return TryWarpToBench(current);
        }

        if (_store.LastBench != null)
        {
            return TryWarpToBench(_store.LastBench);
        }

        ApManager.Instance?.PushToast("No bench discovered yet.", ToastKind.Error);
        return false;
    }

    internal bool TryRecoverToBench()
    {
        if (!PlayerOptions.BenchRecovery.Value || _store.LastBench is not BenchEntry bench)
        {
            ApManager.Instance?.PushToast("Rest at a bench before using recovery.", ToastKind.Error);
            return false;
        }
        return TryWarpToBench(bench, recoverInputLock: true);
    }

    internal bool TryWarpToBench(BenchEntry bench, bool recoverInputLock = false)
    {
        if (bench == null || string.IsNullOrWhiteSpace(bench.SceneName) || string.IsNullOrWhiteSpace(bench.MarkerName))
            return false;
        if (_warping || BenchWarpPasses.ShouldBlock(bench.SceneName)) return false;

        string? currentScene = GameManager._instance?.GetSceneNameString();
        if (SealGuard.ShouldBlock(currentScene, bench.SceneName))
        {
            return false;
        }

        if (!TravelGuard.CanLeave(out string reason, recoverInputLock))
        {
            ApManager.Instance?.PushToast($"Benchwarp refused: {reason}", ToastKind.Error);
            HkssPlugin.Log.LogInfo($"[Benchwarp] Refused: {reason}");
            return false;
        }

        SetPanelOpen(false);
        ApOverlay.ClosePanel();
        _warping = true;
        StartCoroutine(WarpToBenchRoutine(bench));
        return true;
    }

    /// <summary>
    /// Warp picked on the map: closes the inventory first, then warps once the player has control
    /// back. The usual travel checks still apply and explain any refusal.
    /// </summary>
    internal bool TryWarpFromMap(BenchEntry bench)
    {
        if (bench == null || _warping || _mapWarpPending || BenchWarpPasses.ShouldBlock(bench.SceneName)) return false;
        string? currentScene = GameManager._instance?.GetSceneNameString();
        if (SealGuard.ShouldBlock(currentScene, bench.SceneName)) return false;
        // Refuse before closing the map: once it is closed this way, only a warp gives control back.
        if (!TravelGuard.CanLeave(out string reason, recoverInputLock: true, fromOpenMap: true))
        {
            ApManager.Instance?.PushToast($"Benchwarp refused: {reason}", ToastKind.Error);
            HkssPlugin.Log.LogInfo($"[Benchwarp] Refused from the map: {reason}");
            return false;
        }
        StartCoroutine(WarpAfterMapCloses(bench));
        return true;
    }

    private IEnumerator WarpAfterMapCloses(BenchEntry bench)
    {
        _mapWarpPending = true;
        // The game sends this before its own scene transitions: it closes the inventory and leaves
        // input locked for the transition to restore, so the warp skips only the input-lock check.
        GameManager._instance?.inventoryFSM?.SendEvent("INVENTORY CANCEL");
        float start = Time.unscaledTime;
        yield return new WaitForSecondsRealtime(MapCloseDelay);
        while (Time.unscaledTime < start + MapCloseTimeout && !TravelGuard.CanLeave(out _, recoverInputLock: true))
            yield return null;
        ReleaseInventoryCloseLock();
        _mapWarpPending = false;
        if (!TryWarpToBench(bench, recoverInputLock: true))
        {
            // The map closed the way scene changes close it, which leaves the hero waiting for one.
            HeroController? hero = HeroController.SilentInstance;
            if (hero != null)
            {
                hero.RegainControl();
                hero.StartAnimationControl();
            }
        }
    }

    /// <summary>
    /// The zoomed world map holds the inventory open with a flag that only its zoom-out clears. Closing
    /// it straight from the zoomed map leaves the flag set, and the next inventory could not be closed.
    /// </summary>
    private static void ReleaseInventoryCloseLock()
    {
        PlayMakerFSM? inventory = GameManager._instance?.inventoryFSM;
        if (inventory == null) return;
        foreach (string name in InventoryCloseLocks)
        {
            HutongGames.PlayMaker.FsmBool? flag = inventory.FsmVariables.FindFsmBool(name);
            if (flag != null) flag.Value = false;
        }
    }

    private static readonly string[] InventoryCloseLocks = { "Do Not Close" };

    private IEnumerator WarpToBenchRoutine(BenchEntry bench)
    {
        GameManager? gm = GameManager._instance;
        HeroController? hero = HeroController.SilentInstance;
        PlayerData? pd = PlayerData.instance;

        if (gm == null || hero == null || pd == null)
        {
            _warping = false;
            yield break;
        }

        HkssPlugin.Log.LogInfo($"[Benchwarp] Warping to {bench.AreaName} — {bench.DisplayName} ({bench.SceneName}/{bench.MarkerName}).");

        pd.respawnScene = bench.SceneName;
        pd.respawnMarkerName = bench.MarkerName;
        // Type 0 is a standing respawn (random starts): forcing 1 would wait for a bench that is not there.
        pd.respawnType = Math.Max(bench.RespawnType, 0);
        pd.atBench = false;

        if (!string.IsNullOrWhiteSpace(bench.MapZoneName)
            && Enum.TryParse(bench.MapZoneName, ignoreCase: true, out MapZone parsedZone))
        {
            pd.mapZone = parsedZone;
        }

#if HOLLOW_KNIGHT
        hero.RelinquishControl();
        hero.AffectedByGravity(false);
        hero.transitionState = HeroTransitionState.EXITING_SCENE;

        if (hero.cState.onConveyor || hero.cState.onConveyorV || hero.cState.inConveyorZone)
        {
            hero.GetComponent<ConveyorMovementHero>()?.StopConveyorMove();
            hero.cState.inConveyorZone = false;
            hero.cState.onConveyor = false;
            hero.cState.onConveyorV = false;
        }

        hero.cState.nearBench = false;
        hero.cState.superDashing = false;
        hero.cState.spellQuake = false;

        gm.cameraCtrl.FadeOut(CameraFadeType.LEVEL_TRANSITION);
        yield return new WaitForSecondsRealtime(0.35f);

        gm.ReadyForRespawn(isFirstLevelForPlayer: false);
        while (gm.IsInSceneTransition) yield return null;

        Time.timeScale = 1f;
        gm.FadeSceneIn();
#elif SILKSONG
        pd.tempRespawnScene = string.Empty;
        pd.tempRespawnMarker = string.Empty;
        pd.tempRespawnType = 0;
        DeliveryQuestItem.BreakAll();
        pd.travelling = false;

        gm.RespawningHero = true;
        gm.BeginSceneTransition(new GameManager.SceneLoadInfo
        {
            SceneName = bench.SceneName,
            EntryGateName = bench.MarkerName,
        });
        while (gm.IsInSceneTransition) yield return null;
#endif

        _warping = false;
    }

    private void OnGUI()
    {
        if (!_panelOpen) return;
        using var _ = UiTheme.UseNativeSkin();

        float w = 380f;
        float h = Mathf.Min(560f, Screen.height - 80f);
        var rect = new Rect(18f, 48f, w, h);

        GUILayout.BeginArea(rect, UiTheme.PanelStyle);
        DrawBenchwarpContents(showHeader: true);
        GUILayout.EndArea();
    }

    internal void DrawBenchwarpContents(bool showHeader)
    {
        UiTheme.EnsureInitialized();

        if (showHeader)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label($"BENCHWARP ({_store.Count})  [{PlayerOptions.GetLabel(Shortcut.Benchwarp)}]", UiTheme.TitleStyle);
            if (UiTheme.Button("×", GUILayout.Width(28f), GUILayout.Height(24f)))
                SetPanelOpen(false);
            GUILayout.EndHorizontal();
            UiTheme.DrawRule(10f, withDiamond: true, tint: new Color(UiTheme.AccentColor().r, UiTheme.AccentColor().g, UiTheme.AccentColor().b, 0.65f));
            GUILayout.Space(4f);
        }

        GUILayout.BeginHorizontal();
        if (UiTheme.PrimaryButton($"Last Bench [{PlayerOptions.GetLabel(Shortcut.LastBench)}]", GUILayout.Height(28f)))
            TryWarpToLastBench();
        if (UiTheme.Button($"Town Gate [{PlayerOptions.GetLabel(Shortcut.TownWarp)}]", GUILayout.Height(28f)))
        {
            SetPanelOpen(false);
            ApOverlay.ClosePanel();
            TownWarp.Instance?.TryWarpToTown();
        }
        GUILayout.EndHorizontal();

        GUILayout.Space(6f);
        GUILayout.BeginHorizontal();
        GUILayout.Label("Filter", UiTheme.DimStyle, GUILayout.Width(44f));
        _searchFilter = UiTheme.TextField(_searchFilter ?? string.Empty);
        if (!string.IsNullOrEmpty(_searchFilter) && UiTheme.Button("Clear", GUILayout.Width(54f), GUILayout.Height(24f)))
            _searchFilter = string.Empty;
        GUILayout.EndHorizontal();

        GUILayout.Space(4f);

        var groups = _store.GetGroupedByArea(_searchFilter);
        if (groups.Count == 0)
        {
            GUILayout.Label(
                _store.Count == 0
                    ? "Sit on any bench to unlock it here."
                    : "No discovered benches match that filter.",
                UiTheme.DimStyle);
            return;
        }

        string? currentScene = GameManager._instance?.GetSceneNameString();
        GUILayout.BeginVertical(UiTheme.InsetBoxStyle, GUILayout.ExpandHeight(true));
        _scrollPos = GUILayout.BeginScrollView(_scrollPos);
        foreach (var (area, benches) in groups)
        {
            UiTheme.SectionHeader(area);
            foreach (BenchEntry bench in benches)
            {
                bool isLast = _store.LastBench != null && _store.LastBench.Equals(bench);
                bool isSealed = SealGuard.IsBlockedForDisplay(currentScene, bench.SceneName);
                string label = isLast ? $"★  {bench.DisplayName}" : bench.DisplayName;
                if (isSealed) label += "  [Sealed]";
                if (isLast
                    ? UiTheme.PrimaryButton(label, GUILayout.Height(25f))
                    : UiTheme.Button(label, GUILayout.Height(25f)))
                {
                    TryWarpToBench(bench);
                }
            }
            GUILayout.Space(6f);
        }
        GUILayout.EndScrollView();
        GUILayout.EndVertical();
    }
}
