using System;
using GlobalEnums;
using HarmonyLib;
using HKSS.Core;
using UnityEngine;

namespace HKSS.Unity;

/// <summary>
/// Enforces opt-in Double Steel Soul across both games of a combo run.
/// Tracks the run's Steel Soul mode and defeat state in <c>state.json</c>, detects permadeath
/// in either game, marks the shared run defeated even while the other game is closed, and
/// surfaces a defeat overlay in both games.
/// </summary>
internal sealed class DoubleSteelSoul : MonoBehaviour
{
    private const float PermaDeathCutsceneTimeoutSeconds = 20f;

    private static bool _enabled;
    private static bool _defeated;
    private static string _defeatedGame = string.Empty;
    private static string _defeatedScene = string.Empty;
    private static bool _overlayVisible;
    private static bool _waitingForPermaDeathCutscene;
    private static float _defeatedLiveAt = -1f;

    private GUIStyle? _titleStyle;
    private GUIStyle? _subtitleStyle;
    private GUIStyle? _bodyStyle;
    private Font? _appliedDisplayFont;
    private Font? _appliedBodyFont;

    internal static bool IsEnabled =>
        _enabled || _defeated || ApManager.Instance?.Client?.DoubleSteelSoul == true;

    internal static bool IsDefeated => _defeated;

    internal static bool IsOverlayVisible => _overlayVisible;

    internal static string DefeatedWorldName => FormatWorldName(_defeatedGame);

    internal static string DefeatedScene => _defeatedScene;

    internal static void RefreshFromDisk()
    {
        if (HkssPlugin.State == null) return;
        RunState state = HkssPlugin.State.Load();
        _enabled = state.DoubleSteelSoul || state.SteelSoulDefeated;
        _defeated = state.SteelSoulDefeated;
        _defeatedGame = state.SteelSoulDefeatedGame ?? string.Empty;
        _defeatedScene = state.SteelSoulDefeatedScene ?? string.Empty;
        if (!_defeated)
        {
            _waitingForPermaDeathCutscene = false;
            _defeatedLiveAt = -1f;
            if (_overlayVisible)
            {
                _overlayVisible = false;
                OverlayCursor.SetOpen(OverlayCursor.Panel.SteelSoul, false);
            }
        }
    }

    internal static void Install(Harmony harmony)
    {
        RefreshFromDisk();

        var playerDead = AccessTools.Method(typeof(GameManager), nameof(GameManager.PlayerDead), new[] { typeof(float) });
        if (playerDead != null)
        {
            harmony.Patch(playerDead, prefix: new HarmonyMethod(typeof(DoubleSteelSoul), nameof(BeforePlayerDead)));
        }
        else
        {
            HkssPlugin.Log.LogWarning("[DoubleSteelSoul] GameManager.PlayerDead not found; permadeath detection may be delayed.");
        }
    }

    internal static void SyncFromSlotData(bool enabled)
    {
        RefreshFromDisk();
        if (enabled)
        {
            _enabled = true;
            HkssPlugin.State?.SetDoubleSteelSoul(true);
            EnsureActivePlayerDataPermadeath();
        }
    }

    internal static void ShowDefeatOverlay()
    {
        RefreshFromDisk();
        if (!_defeated) return;
        _waitingForPermaDeathCutscene = false;
        EnsureActivePlayerDataPermadeath();
        ApOverlay.ClosePanel();
        Benchwarp.Instance?.SetPanelOpen(false);
        GameManager? gm = GameManager._instance;
        if (gm != null && gm.IsGameplayScene())
        {
            HeroController.SilentInstance?.RelinquishControl();
        }
        if (_overlayVisible) return;
        _overlayVisible = true;
        OverlayCursor.SetOpen(OverlayCursor.Panel.SteelSoul, true);
    }

    internal static void RecordLoadedDeadSave(string? sceneName)
    {
        if (!IsEnabled) return;
        RecordDefeat(sceneName, waitForPermaDeathCutscene: false);
    }

    internal static string FormatWorldName(string gameKey) => gameKey switch
    {
        "hollow_knight" => "Hallownest",
        "silksong" => "Pharloom",
        _ => "this run",
    };

    private static void BeforePlayerDead(GameManager __instance)
    {
        if (__instance == null) return;
        PlayerData? pd = __instance.playerData;
        if (pd == null) return;

        if (IsPermaDead(pd))
        {
            RecordDefeat(__instance.sceneName, waitForPermaDeathCutscene: true);
        }
    }

    private static void RecordDefeat(string? sceneName, bool waitForPermaDeathCutscene)
    {
        if (!IsEnabled) return;
        if (HkssPlugin.State == null) return;

        string scene = sceneName ?? string.Empty;
        bool newlyDefeated = HkssPlugin.State.MarkSteelSoulDefeated(HkssPlugin.ThisGame, scene);
        RefreshFromDisk();
        RunStatsTracker.Flush();

        if (newlyDefeated)
        {
            if (waitForPermaDeathCutscene)
            {
                _waitingForPermaDeathCutscene = true;
                _defeatedLiveAt = Time.unscaledTime;
            }
            string world = ItemRouter.WorldName(HkssPlugin.ThisGame);
            string where = string.IsNullOrWhiteSpace(scene) ? world : $"{world} ({scene})";
            HkssPlugin.Log.LogWarning($"[DoubleSteelSoul] Steel Soul run defeated in {where}.");
            ApManager.Instance?.PushToast($"Steel Soul defeated in {world} — run ended.", ToastKind.Error);
        }
    }

    private static bool IsPermaDead(PlayerData? pd)
    {
        if (pd == null) return false;
#if HOLLOW_KNIGHT
        return pd.permadeathMode == 2;
#elif SILKSONG
        return pd.permadeathMode == PermadeathModes.Dead;
#endif
    }

    private static void EnsureActivePlayerDataPermadeath()
    {
        PlayerData? pd = PlayerData.instance;
        if (pd == null) return;

        if (_defeated)
        {
#if HOLLOW_KNIGHT
            if (pd.permadeathMode != 2) pd.permadeathMode = 2;
#elif SILKSONG
            if (pd.permadeathMode != PermadeathModes.Dead) pd.permadeathMode = PermadeathModes.Dead;
#endif
            return;
        }

        if (!_enabled) return;

#if HOLLOW_KNIGHT
        if (pd.permadeathMode == 0)
        {
            pd.permadeathMode = 1;
            HkssPlugin.Log.LogInfo("[DoubleSteelSoul] Enabled Steel Soul on active Hollow Knight save.");
        }
#elif SILKSONG
        if (pd.permadeathMode == PermadeathModes.Off)
        {
            pd.permadeathMode = PermadeathModes.On;
            HkssPlugin.Log.LogInfo("[DoubleSteelSoul] Enabled Steel Soul on active Silksong save.");
        }
#endif
    }

    private void OnEnable() => UnityEngine.SceneManagement.SceneManager.activeSceneChanged += OnActiveSceneChanged;

    private void OnDisable() => UnityEngine.SceneManagement.SceneManager.activeSceneChanged -= OnActiveSceneChanged;

    private void OnDestroy()
    {
        if (_overlayVisible)
        {
            _overlayVisible = false;
            OverlayCursor.SetOpen(OverlayCursor.Panel.SteelSoul, false);
        }
    }

    private void OnActiveSceneChanged(UnityEngine.SceneManagement.Scene from, UnityEngine.SceneManagement.Scene to)
    {
        string sceneName = to.name ?? string.Empty;
        if (string.Equals(sceneName, "PermaDeath", StringComparison.Ordinal))
        {
            RecordDefeat(from.name, waitForPermaDeathCutscene: true);
            return;
        }

        if (IsDefeated && string.Equals(sceneName, "Menu_Title", StringComparison.Ordinal))
        {
            ShowDefeatOverlay();
            return;
        }

        GameManager? gm = GameManager._instance;
        if (gm != null && gm.IsGameplayScene())
        {
            if (!_defeated && IsEnabled && IsPermaDead(PlayerData.instance))
            {
                RecordDefeat(sceneName, waitForPermaDeathCutscene: false);
            }
            EnsureActivePlayerDataPermadeath();
            if (IsDefeated && !_waitingForPermaDeathCutscene)
            {
                ShowDefeatOverlay();
            }
        }
    }

    private void Update()
    {
        if (!_defeated && IsEnabled)
        {
            PlayerData? pd = PlayerData.instance;
            if (pd != null && IsPermaDead(pd))
            {
                RecordDefeat(GameManager._instance?.sceneName, waitForPermaDeathCutscene: true);
            }
        }

        if (_defeated && !_overlayVisible)
        {
            GameManager? gm = GameManager._instance;
            string scene = gm?.sceneName ?? string.Empty;
            if (string.Equals(scene, "PermaDeath", StringComparison.Ordinal))
            {
                return;
            }
            if (_waitingForPermaDeathCutscene)
            {
                bool onMenu = string.Equals(scene, "Menu_Title", StringComparison.Ordinal);
                bool timedOut = _defeatedLiveAt >= 0f && Time.unscaledTime - _defeatedLiveAt >= PermaDeathCutsceneTimeoutSeconds;
                if (!onMenu && !timedOut) return;
                _waitingForPermaDeathCutscene = false;
            }
            if (AutoLoad.IsReady)
            {
                ShowDefeatOverlay();
            }
        }
    }

    private void EnsureStyles()
    {
        UiTheme.EnsureInitialized();
        Font? displayFont = UiTheme.DisplayBold;
        Font? bodyFont = UiTheme.BodyFont;
        if (_titleStyle != null && _appliedDisplayFont == displayFont && _appliedBodyFont == bodyFont)
            return;

        _appliedDisplayFont = displayFont;
        _appliedBodyFont = bodyFont;

        _titleStyle = new GUIStyle(GUI.skin.label)
        {
            font = displayFont,
            alignment = TextAnchor.MiddleCenter,
            fontSize = 23,
            fontStyle = FontStyle.Bold,
            normal = { textColor = UiTheme.DangerColor },
        };
        _subtitleStyle = new GUIStyle(GUI.skin.label)
        {
            font = UiTheme.DisplayRegular ?? displayFont,
            alignment = TextAnchor.MiddleCenter,
            fontSize = 14,
            fontStyle = FontStyle.Bold,
            normal = { textColor = UiTheme.GoldColor },
        };
        _bodyStyle = new GUIStyle(GUI.skin.label)
        {
            font = bodyFont,
            alignment = TextAnchor.MiddleCenter,
            fontSize = UiTheme.BodySize(14),
            wordWrap = true,
            normal = { textColor = UiTheme.Ink },
        };
    }

    private void OnGUI()
    {
        if (!_overlayVisible) return;

        using var _ = UiTheme.UseNativeSkin();
        EnsureStyles();
        GUI.depth = -100;
        GUI.Box(new Rect(0f, 0f, Screen.width, Screen.height), GUIContent.none, UiTheme.ScrimStyle);

        float w = Mathf.Min(540f, Screen.width - 40f);
        float h = 285f;
        var rect = new Rect((Screen.width - w) * 0.5f, (Screen.height - h) * 0.5f, w, h);

        GUILayout.BeginArea(rect, UiTheme.SteelSoulCardStyle);
        UiTheme.DrawRule(10f, withDiamond: true, tint: new Color(UiTheme.DangerColor.r, UiTheme.DangerColor.g, UiTheme.DangerColor.b, 0.65f));
        GUILayout.Space(4f);
        GUILayout.Label("DOUBLE STEEL SOUL — DEFEATED", _titleStyle);
        GUILayout.Space(4f);

        string where = string.IsNullOrWhiteSpace(_defeatedScene)
            ? $"Fell in {DefeatedWorldName}"
            : $"Fell in {DefeatedWorldName} ({_defeatedScene})";
        GUILayout.Label(where, _subtitleStyle);
        GUILayout.Space(4f);
        UiTheme.DrawRule(10f, withDiamond: true, tint: new Color(UiTheme.GoldColor.r, UiTheme.GoldColor.g, UiTheme.GoldColor.b, 0.55f));
        GUILayout.Space(8f);

        GUILayout.Label(
            "A Steel Soul death in either world ends the combo run. Both Hallownest and Pharloom saves are defeated.\n\nReturn to the HKSS Launcher to reset the run with fresh saves in both games.",
            _bodyStyle);
        GUILayout.FlexibleSpace();

        GUILayout.BeginHorizontal();
        GUILayout.FlexibleSpace();
        if (UiTheme.DangerButton("Quit to Launcher", GUILayout.Width(210f), GUILayout.Height(36f)))
        {
            Application.Quit();
        }
        GUILayout.FlexibleSpace();
        GUILayout.EndHorizontal();

        GUILayout.EndArea();
    }
}
